using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.ProposedTargetAdapter;
using Qub3.TargetProposal;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Native equivalent of _head.html .status/.abil, _partB.js hudDOM/drawHUD.
    // Pure readout conversion is in Core/HudReadout.cs. IMGUI draws no player controls.
    public sealed partial class NativeHUD : MonoBehaviour
    {
        // CSS px = device px * devicePixelRatio; the browser HUD never grows with resolution.
        // Small windows shrink so the fixed panels keep clear of each other.
        public static float HudScale
        {
            get
            {
                float dpr = Screen.dpi > 0 ? Mathf.Round(Screen.dpi / 96f * 4) / 4 : 1;
                float baseScale = Mathf.Max(.5f, Mathf.Min(Mathf.Clamp(dpr, 1, 4),
                    Mathf.Min(Screen.width / 960f, Screen.height / 540f)));
                float maxScale = Mathf.Max(.5f, Mathf.Min(Screen.width / 640f, Screen.height / 360f));
                return Mathf.Clamp(baseScale * NativeUiTheme.UiScale, .5f, maxScale);
            }
        }

        // Crosshair locked to the exact center of the screen (top-left origin).
        public static Vector2 ReticleScreen(NativeApp host, Game game)
        {
            return new Vector2(Screen.width * .5f, Screen.height * .5f);
        }

        NativeApp app;
        readonly NativeControlLegend controls = new NativeControlLegend();
        // The native-only panel reserves the exact source-sized card drawn below.
        public bool TryTargetCardBounds(out HudCollisionLayout.Box bounds)
        {
            bounds = default;
            if (app == null || app.IsOverlayOpen || cachedGame != app.CurrentGame || cached == null
                || Screen.width <= 760 || app.View == null || !app.View.FlightCamera) return false;
            Game game = cachedGame;
            if (game.Sector == "tut") return false;
            var frame = app.TargetFrame;
            if (!TryTargetShip(game, frame, out var ship) || ship.Name == null) return false;
            string shield = ship.Loadout?["shd"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                ? (string)ship.Loadout["shd"] : null;
            bool shieldRow = TargetHudGeometry.TryShield(shield, out _);
            bool throughRow = false;
            if (game.Ships.TryGetValue(game.You, out var local))
            {
                string primary = local.Loadout?["wep"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                    ? (string)local.Loadout["wep"] : null;
                string secondary = local.Loadout?["wep2"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                    ? (string)local.Loadout["wep2"] : null;
                throughRow = TargetHudGeometry.TryThroughPercent(primary, shield, out _)
                    && TargetHudGeometry.TryThroughPercent(secondary, shield, out _);
            }
            Styles();
            string title = ship.Name + " · " + Classification(ship.Npc, ship.Human);
            string through = null;
            if (throughRow && game.Ships.TryGetValue(game.You, out var source))
            {
                string primary = source.Loadout?["wep"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                    ? (string)source.Loadout["wep"] : null;
                string secondary = source.Loadout?["wep2"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                    ? (string)source.Loadout["wep2"] : null;
                TargetHudGeometry.TryThroughPercent(primary, shield, out int a);
                TargetHudGeometry.TryThroughPercent(secondary, shield, out int b);
                through = "Damage through shield: " + a + "% primary · " + b + "% secondary";
            }
            double scale = HudScale;
            var logical = HudCollisionLayout.LogicalTargetCard(Screen.width / scale,
                CardRowHeight(title, cardTitle),
                CardRowHeight(shieldRow && TargetHudGeometry.TryShield(shield, out string shieldName)
                    ? shieldName : null, cardLine), CardRowHeight(through, cardSmall));
            bounds = new HudCollisionLayout.Box(logical.X * scale, logical.Y * scale,
                logical.Width * scale, logical.Height * scale);
            return bounds.Valid;
        }

        static bool TryTargetShip(Game game, AdvisoryResult frame, out RemoteShip ship)
        {
            ship = null;
            return game != null && frame != null && frame.FrameKnown
                && frame.SelectionIdentity is TargetActor actor && actor.Alive == true
                && !actor.Hidden && actor.EngineOff != true && actor.Cloaked != true
                && game.Ships.TryGetValue(actor.Id, out ship) && !ship.Hidden
                && ship.ScopeSpawn >= 0;
        }

        // drawHUD already draws this selected enemy label below its bracket.
        // Do not suppress WorldView's extra label without the same admitted
        // projected bracket (including the original 16px screen inset).
        public int SelectedProjectedLabelId()
        {
            if (app == null || app.IsOverlayOpen || cachedGame != app.CurrentGame || cached == null
                || app.View == null || !app.View.FlightCamera) return -1;
            var frame = app.TargetFrame;
            if (!TryTargetShip(cachedGame, frame, out var ship) || ship.Name == null
                || !(frame.SelectionIdentity is TargetActor actor)) return -1;
            var camera = app.View.FlightCamera;
            var point = camera.WorldToScreenPoint(app.View.Relative(actor.Position));
            float scale = HudScale;
            if (scale <= 0) return -1;
            double distance = Vector3.Distance(camera.transform.position, app.View.Relative(actor.Position));
            return TargetHudGeometry.TryBracket(ship.Hull, distance, point.z, point.x / scale,
                (Screen.height - point.y) / scale, Screen.width / scale, Screen.height / scale, out _)
                ? actor.Id : -1;
        }
        // WorldView captures the very same pose clock BEFORE Pump used to draw meshes.
        public bool ProjectedCuesActive => app != null && !app.IsOverlayOpen
            && cachedGame == app.CurrentGame && cached != null && app.View != null
            && app.View.TryHudFrame(cachedGame, out _);
        readonly HudCollisionLayout.Box[] projectedLabels = new HudCollisionLayout.Box[32];
        int projectedLabelCount;
        bool gameHubForGateLabels;
        Vector2 wtChasePos;
        bool wtChaseReady;
        sealed class NameCache { public string Name, Text; public int Meters; }
        readonly System.Collections.Generic.Dictionary<RemoteShip, NameCache> carryLabels =
            new System.Collections.Generic.Dictionary<RemoteShip, NameCache>();
        GUIStyle carryingText;
        readonly System.Collections.Generic.Dictionary<RemoteShip, NameCache> allyLabels =
            new System.Collections.Generic.Dictionary<RemoteShip, NameCache>();
        readonly System.Collections.Generic.Dictionary<RemoteShip, NameCache> capitalLabels =
            new System.Collections.Generic.Dictionary<RemoteShip, NameCache>();
        readonly string[] gateLabels = new string[SectorNavigation.MaxGates];
        readonly string[] gateNames = new string[SectorNavigation.MaxGates];
        readonly int[] gateMeters = new int[SectorNavigation.MaxGates];
        int carrierMeters = -1;
        string carrierLabel;
        readonly GUIContent measureContent = new GUIContent();
        GUIStyle gateText, gateDanger, capitalText, allyText, partyText;
        GUIStyle edgeBlue, edgeDanger, edgeEnemy, edgeAlly;
        // Fixed semantic gameplay colors — never overridden by UI theme so gates, Haven route, and player markers stay unmistakable.
        static readonly Color GateBlue = new Color(0.35f, 0.90f, 1.00f, 1f);
        static readonly Color GateRed = new Color(1.00f, 0.28f, 0.24f, 1f);
        Texture2D arrowTexture;
        HudReadout cached;
        Game cachedGame;
        float nextReadout;
        GUIStyle targetCenterEnemy, targetCenterBright, targetLocked;
        RemoteShip targetTextShip, targetCardShip;
        string targetTextName, targetCardName, targetTextTitle, targetTextShield, targetTextThrough, targetTextLabel;
        int targetTextMeters = -1;
        bool targetTextShowShield;
        string targetPrimary, targetSecondary, targetNpc, targetLabelShield;
        bool? targetHuman;

        readonly string[] arenaProgress = new string[3];
        readonly string[] arenaDistances = new string[3];
        readonly int[] arenaMeters = { -1, -1, -1 };
        readonly string[] arenaLetters = { "A", "B", "C" };
        GUIStyle arenaScore, arenaTime, arenaBeacon, arenaNav, arenaEdge, arenaTurret;
        readonly string[] turretLabels = new string[21];
        string arenaClock, arenaTitle;
        int arenaClockSeconds = -1, arenaTitleGoal = -1, arenaOwnScore = -1, arenaEnemyScore = -1;
        string arenaOwnText, arenaEnemyText;
        string arenaTitleMode, arenaTitleTrial;
        bool? arenaTitlePractice, arenaTitleSkirmish;

        // Admission is tied to the same Game, server generation/world/MID and
        // world readiness as the projected ship/gate paths. End/leave/Hub has
        // no objective labels, even if an older bc array still exists.
        bool ArenaCurrent(Game game) => game != null && game.CompetitiveSupported
            && game.Generation == game.Session.Generation
            && ArenaPresentation.CanShow(game.Matches, game.Generation, game.WorldEpoch,
                game.MatchMid, game.Sector, game.Session.Connected, game.Playing,
                game.World.Ready, app == null || app.IsOverlayOpen);

        void DrawArenaScore(Game game, float cx)
        {
            if (!ArenaCurrent(game)) return;
            var state = game.Matches;
            if (state.SecondsKnown)
            {
                if (arenaClockSeconds != state.Seconds)
                {
                    arenaClockSeconds = state.Seconds;
                    arenaClock = ArenaPresentation.Timer(state.Seconds);
                }
            }
            else arenaClock = null;
            int ownScore = state.Team == 0 ? state.Score0 : state.Score1;
            int enemyScore = state.Team == 0 ? state.Score1 : state.Score0;
            if (ownScore != arenaOwnScore) { arenaOwnScore = ownScore; arenaOwnText = ownScore.ToString(); }
            if (enemyScore != arenaEnemyScore) { arenaEnemyScore = enemyScore; arenaEnemyText = enemyScore.ToString(); }
            if (state.Goal.HasValue)
            {
                if (arenaTitleMode != state.Mode || arenaTitleGoal != state.Goal.Value
                    || arenaTitlePractice != state.Practice || arenaTitleSkirmish != state.Skirmish
                    || arenaTitleTrial != state.Trial)
                {
                    arenaTitleMode = state.Mode; arenaTitleGoal = state.Goal.Value;
                    arenaTitlePractice = state.Practice; arenaTitleSkirmish = state.Skirmish;
                    arenaTitleTrial = state.Trial;
                    arenaTitle = (state.Trial != null ? "SHIP TRIAL · " : state.Mode == "solo" ? "RANKED 1v1 · "
                        : state.Mode == "duel" ? "HUB DUEL · " : "")
                        + (state.Practice == true ? (state.Skirmish == true ? "unranked skirmish · " : "practice · ") : "")
                        + "first to " + state.Goal.Value;
                }
            }
            string title = state.Goal.HasValue ? arenaTitle : null;
            // flex: 6/18 padding, 18 gap, digits min-width 1.6em.
            float middle = Mathf.Max(TextWidth(arenaClock, arenaTime), TextWidth(title, arenaSmall));
            float total = 2 + 36 + 108 + 36 + Mathf.Ceil(middle);
            float left = cx - total / 2;
            Box(new Rect(left, 14, total, 48));
            arenaScore.normal.textColor = Ally;
            Label(new Rect(left + 19, 21, 54, 34), arenaOwnText, arenaScore);
            arenaScore.normal.textColor = Enemy;
            Label(new Rect(left + total - 73, 21, 54, 34), arenaEnemyText, arenaScore);
            if (arenaClock != null) Label(new Rect(left + 91, 21, middle, 22), arenaClock, arenaTime);
            if (title != null) Label(new Rect(left + 91, 43, middle, 13), title, arenaSmall);
            if (state.Mode != "dom" || state.Beacons == null || state.Beacons.Count != 3) return;
            for (int i = 0; i < 3; i++)
            {
                var b = state.Beacons[i];
                float x = cx - 77 + 54 * i;
                var color = RuntimeColor(ArenaPresentation.Look(b, state.Team));
                if (b.State == 2) color.a = .55f + .45f * Mathf.Sin(Time.unscaledTime * 5);
                Box(new Rect(x, 84, 46, 34));
                arenaBeacon.normal.textColor = color;
                Label(new Rect(x, 88, 46, 24), arenaLetters[i], arenaBeacon);
                if (b.Progress != 0)
                    Fill(new Rect(x + 1, 114, 44 * (float)Math.Abs(b.Progress), 3),
                        RuntimeColor(ArenaPresentation.ProgressColor(b, state.Team)));
            }
        }

        void DrawArenaMarkers(Game game, float scale, float w, float h)
        {
            if (!ArenaCurrent(game) || game.Matches.Mode != "dom"
                || game.Matches.Beacons == null || game.Matches.Beacons.Count != 3
                || app.View == null || !app.View.TryHudFrame(game, out _)) return;
            var camera = app.View.FlightCamera;
            for (int i = 0; i < 3; i++)
            {
                var b = game.Matches.Beacons[i];
                V3 pos = ArenaPresentation.Positions[i];
                var color = RuntimeColor(ArenaPresentation.Look(b, game.Matches.Team));
                // Navigation uses the actual fixed original beacon, not a guessed actor.
                Vector3 world = app.View.Relative(pos);
                Vector3 point = camera.WorldToScreenPoint(world);
                double distance = (pos - game.Predictor.State.Position).Length;
                if (double.IsNaN(distance) || double.IsInfinity(distance)) continue;
                int meters = TargetHudGeometry.DistanceLabel(distance);
                if (arenaMeters[i] != meters)
                {
                    arenaMeters[i] = meters;
                    arenaProgress[i] = "Beacon " + arenaLetters[i];
                    arenaDistances[i] = meters + "m";
                }
                float x = point.x / scale, y = h - point.y / scale;
                bool on = point.z > 1 && x > 28 && x < w - 28 && y > 40 && y < h - 28;
                if (!on)
                {
                    var local = camera.transform.InverseTransformPoint(world);
                    arenaEdge.normal.textColor = color;
                    DrawEdge(local.x, local.y, w, h, color, 1, arenaProgress[i], arenaNav);
                    continue;
                }
                arenaNav.normal.textColor = color;
                GUI.color = new Color(1, 1, 1, b.State == 2 ? .55f + .45f * Mathf.Sin(Time.unscaledTime * 5) : 1);
                arenaBeacon.normal.textColor = color;
                Baseline(x, y - 30, 56, arenaLetters[i], arenaBeacon);
                arenaEdge.normal.textColor = color;
                Baseline(x, y - 16, 84, arenaDistances[i], canvasText, color);
                GUI.color = Color.white;
            }
        }
        void Update()
        {
            if (app == null || app.IsOverlayOpen)
            {
                cached = null;
                cachedGame = null;
                return;
            }
            if (cachedGame != app.CurrentGame || Time.unscaledTime >= nextReadout)
            {
                if (!ReferenceEquals(cachedGame, app.CurrentGame))
                {
                    allyLabels.Clear(); capitalLabels.Clear(); carryLabels.Clear();
                    Array.Clear(arenaProgress, 0, arenaProgress.Length);
                    arenaMeters[0] = arenaMeters[1] = arenaMeters[2] = -1;
                    arenaClockSeconds = arenaTitleGoal = arenaOwnScore = arenaEnemyScore = -1;
                    Array.Clear(gateLabels, 0, gateLabels.Length);
                    cargoRevision = -1;
                    scoopTitle = null;
                }
                cachedGame = app.CurrentGame;
                cached = HudReadout.From(cachedGame);
                nextReadout = Time.unscaledTime + .1f;
            }
        }

        int themeRevision = -1;
        GUIStyle text, dim, number, big, unit, center,
            skillKey, skillName, wideName, wideSub, cargoText, cargoSub, cargoGoal,
            canvasText, miningText, hintText, arenaSmall, routeText,
            cardTitle, cardLine, cardSmall;
        static Color Panel => NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .70f);
        static Color Line => NativeUiTheme.Border;
        static Color Ink => NativeUiTheme.Ink;
        static Color Muted => NativeUiTheme.InkDim;
        static readonly Color Ally = new Color(0.24f, 0.91f, 0.82f, 1f);
        static Color ShieldColor => NativeUiTheme.Secondary;
        static Color BoostColor => NativeUiTheme.Gold;
        static readonly Color Enemy = new Color(1.00f, 0.35f, 0.30f, 1f);
        static Color Accent => NativeUiTheme.Accent;
        static Color Violet => NativeUiTheme.AccentSoft;

        static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString(value, out Color color);
            return color;
        }

        static Color RuntimeColor(string value)
        {
            if (string.IsNullOrEmpty(value)) return Ink;
            switch (value.Trim().ToLowerInvariant())
            {
                case "rgba(255,255,255,.85)":
                    return NativeUiTheme.WithAlpha(Ink, .85f);
                case "#5ff7e6": case "#3ee8d2": return Ally;
                case "#ffb35c": case "#ffd23d": return BoostColor;
                case "#c58bff": return Violet;
                case "#ff5a4c": return Enemy;
                case "#8899aa": return Muted;
                case "rgba(6,9,15,.75)":
                    return NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .85f);
            }
            if (value.StartsWith("rgba(", StringComparison.Ordinal) && value.EndsWith(")", StringComparison.Ordinal))
            {
                var parts = value.Substring(5, value.Length - 6).Split(',');
                if (parts.Length == 4
                    && float.TryParse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float r)
                    && float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float g)
                    && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float b)
                    && float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float a))
                    return new Color(r / 255f, g / 255f, b / 255f, a);
            }
            return NativeUiTheme.RemapLegacy(value, Ink);
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
            for (int i = 0; i < turretLabels.Length; i++) turretLabels[i] = "TURRET " + i + "s";
        }

        static GUIStyle Make(NativeFonts.Face face, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter, bool wrap = false)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = size, alignment = anchor, wordWrap = wrap,
                clipping = TextClipping.Overflow, richText = false,
                padding = new RectOffset(), margin = new RectOffset(),
            };
            style.normal.textColor = color;
            return NativeFonts.Apply(style, face);
        }

        // #hud is Oxanium (400 resolves to the 600 face); canvas labels are Chakra Petch.
        void Styles()
        {
            if (text != null && themeRevision == NativeUiTheme.Revision)
                return;
            themeRevision = NativeUiTheme.Revision;
            const NativeFonts.Face oxa = NativeFonts.Face.OxaniumSemiBold,
                heavy = NativeFonts.Face.OxaniumExtraBold,
                chakra = NativeFonts.Face.ChakraRegular;
            text = Make(oxa, 13, Ink, TextAnchor.MiddleLeft);
            dim = Make(oxa, 12, Muted, TextAnchor.MiddleLeft);
            number = Make(oxa, 13, Ink, TextAnchor.MiddleRight);
            big = Make(heavy, 30, Ink, TextAnchor.MiddleLeft);
            unit = Make(oxa, 12, Muted, TextAnchor.MiddleLeft);
            center = Make(heavy, 13, Ink);
            skillKey = Make(heavy, 13, Ally);
            skillName = Make(oxa, 11, Muted, TextAnchor.MiddleCenter, true);
            wideName = Make(heavy, 15, Ink, TextAnchor.MiddleCenter, true);
            wideSub = Make(chakra, 12, Muted, TextAnchor.MiddleCenter, true);
            cargoText = Make(oxa, 14, Ink);
            cargoSub = Make(oxa, 12, Muted);
            cargoGoal = Make(oxa, 12, Ally);
            canvasText = Make(chakra, 12, Ink);
            miningText = Make(chakra, 12, Ink);
            hintText = Make(oxa, 13, Ink);
            arenaSmall = Make(chakra, 11, Muted);
            routeText = Make(NativeFonts.Face.ChakraSemiBold, 16, Ink);
            cardTitle = Make(heavy, 12, Ink, TextAnchor.MiddleLeft, true);
            cardLine = Make(oxa, 12, Ink, TextAnchor.MiddleLeft, true);
            cardSmall = Make(oxa, 10, Muted, TextAnchor.MiddleLeft, true);
            targetCenterEnemy = Make(chakra, 12, Enemy);
            targetCenterBright = Make(chakra, 12, BoostColor);
            targetLocked = Make(heavy, 12, Enemy);
            gateText = Make(chakra, 12, GateBlue);
            gateDanger = Make(chakra, 12, GateRed);
            capitalText = Make(chakra, 12, Ally);
            allyText = Make(chakra, 12, Ally);
            partyText = Make(chakra, 12, NativePartyHud.PartyColor);
            edgeBlue = Make(NativeFonts.Face.ChakraSemiBold, 12, GateBlue);
            edgeDanger = Make(NativeFonts.Face.ChakraSemiBold, 12, GateRed);
            edgeEnemy = Make(NativeFonts.Face.ChakraSemiBold, 12, Enemy);
            edgeAlly = Make(NativeFonts.Face.ChakraSemiBold, 12, Ally);
            arenaTurret = Make(chakra, 10, Ink);
            arenaScore = Make(heavy, 34, Ink);
            arenaTime = Make(oxa, 20, Ink);
            arenaBeacon = Make(heavy, 16, Ink);
            arenaNav = Make(heavy, 16, Ink);
            arenaEdge = Make(NativeFonts.Face.ChakraSemiBold, 12, Ink);
            carryingText = Make(chakra, 11, BoostColor);
            xpLevelStyle = Make(heavy, 12, Accent, TextAnchor.MiddleLeft);
            xpValueStyle = Make(oxa, 11, Ink, TextAnchor.MiddleRight);
            lootMetaStyle = Make(heavy, 10, Ink, TextAnchor.MiddleLeft);
            lootNameStyle = Make(heavy, 13, Ink, TextAnchor.MiddleLeft);
            lootPerkStyle = Make(chakra, 11, Muted, TextAnchor.MiddleLeft, true);
        }

        GUIStyle xpLevelStyle, xpValueStyle, lootMetaStyle, lootNameStyle, lootPerkStyle;

        static int ReadHudInt(JObject obj, string key, int fallback = 0)
        {
            var t = obj?[key];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer) return (int)(long)t;
            if (t.Type == JTokenType.Float) return (int)Math.Round((double)t);
            return fallback;
        }

        static double ReadHudDouble(JObject obj, string key, double fallback = 0.0)
        {
            var t = obj?[key];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (double)t;
            return fallback;
        }

        static string ReadHudString(JObject obj, string key, string fallback = "")
        {
            var t = obj?[key];
            return t != null && t.Type == JTokenType.String ? (string)t : fallback;
        }

        static Color RarityColor(JObject item)
        {
            string explicitHex = ReadHudString(item, "color");
            if (!string.IsNullOrEmpty(explicitHex) && ColorUtility.TryParseHtmlString(explicitHex, out var parsed))
                return parsed;
            switch (ReadHudString(item, "rarity").Trim().ToLowerInvariant())
            {
                case "uncommon": return Hex("#4ccb65");
                case "rare": return Hex("#549dff");
                case "epic": return Hex("#ffb85c");
                case "legendary": return Hex("#ff4db8");
                case "relic":
                case "mythic":
                case "unique":
                    return Hex("#3cf0ff");
                default:
                    return Hex("#a3a3a3");
            }
        }

        void DrawPilotXpStrip(Game game, float w, float h, bool cockpit)
        {
            if (game == null) return;
            // Avoid overlapping the docked bottom quick-bar while docked.
            if (game.Docked && app != null && app.DockedQuickBarVisible) return;

            var prog = game.PilotProgression;
            int level = prog != null ? Math.Max(1, ReadHudInt(prog, "level", 1)) : 1;
            int maxLevel = prog != null ? Math.Max(1, ReadHudInt(prog, "maxLevel", 60)) : 60;
            int xpInto = prog != null ? Math.Max(0, ReadHudInt(prog, "xpIntoLevel", 0)) : 0;
            int xpNext = prog != null ? Math.Max(0, ReadHudInt(prog, "xpForNext", 100)) : 100;
            double pct = prog != null ? ReadHudDouble(prog, "pct", -1.0) : -1.0;
            float fill;
            if (level >= maxLevel)
                fill = 1f;
            else if (pct >= 0.0)
                fill = Mathf.Clamp01((float)(pct > 1.0 ? pct / 100.0 : pct));
            else
                fill = xpNext > 0 ? Mathf.Clamp01((float)xpInto / xpNext) : 0f;

            // Sleek GW2-style bottom-edge XP bar visible in both third-person and first-person (cockpit) POV.
            float marginX = 24f;
            float stripW = Mathf.Max(260f, w - marginX * 2f);
            float stripH = 18f;
            float x = (w - stripW) * 0.5f;
            float y = h - stripH - 4f;

            var rect = new Rect(x, y, stripW, stripH);
            Fill(rect, NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .84f));
            Border(rect);

            Color barAccent = level >= maxLevel ? NativeUiTheme.Gold : Accent;
            Fill(new Rect(x, y, 3f, stripH), barAccent);

            // Left level badge
            xpLevelStyle.normal.textColor = barAccent;
            Label(new Rect(x + 8f, y + 1f, 56f, 16f), "LV " + level, xpLevelStyle);

            // Right XP numeric readout
            string xpLabel = level >= maxLevel
                ? "MAX LV " + maxLevel
                : xpInto.ToString("N0", CultureInfo.InvariantCulture) + " / "
                    + xpNext.ToString("N0", CultureInfo.InvariantCulture) + " XP ("
                    + Mathf.RoundToInt(fill * 100f) + "%)";
            float rightW = 164f;
            xpValueStyle.normal.textColor = Ink;
            Label(new Rect(x + stripW - rightW - 8f, y + 1f, rightW, 16f), xpLabel, xpValueStyle);

            // Segmented progress track between level badge and numeric readout
            float barX = x + 64f;
            float barW = Mathf.Max(80f, stripW - 64f - rightW - 14f);
            float barY = y + 6f;
            float barH = 6f;
            Fill(new Rect(barX, barY, barW, barH), NativeUiTheme.SurfaceCard);
            if (fill > 0.001f)
            {
                float fillW = barW * fill;
                Color fillCol = level >= maxLevel ? NativeUiTheme.Gold : Ally;
                Fill(new Rect(barX, barY, fillW, barH), fillCol);
                Fill(new Rect(barX + Mathf.Max(0f, fillW - 2f), barY, 2f, barH),
                    NativeUiTheme.WithAlpha(Color.white, .85f));
            }
            // 10 subtle GW2-style segment notches
            Color notchCol = NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .75f);
            for (int seg = 1; seg < 10; seg++)
                Fill(new Rect(barX + barW * (seg * 0.1f), barY, 1f, barH), notchCol);
        }

        void DrawLootToasts(Game game, float w, float h)
        {
            if (game == null || game.RecentLootToasts.Count == 0) return;
            double now = Clock.Milliseconds / 1000.0;

            var active = new List<LootToast>(4);
            for (int i = game.RecentLootToasts.Count - 1; i >= 0 && active.Count < 4; i--)
            {
                var t = game.RecentLootToasts[i];
                if (t != null && t.ExpiresAt > now)
                    active.Add(t);
            }
            if (active.Count == 0) return;

            float toastW = Mathf.Min(312f, w * 0.36f);
            float x = w - 20f - toastW;
            float y = 18f;

            for (int i = 0; i < active.Count; i++)
            {
                var toast = active[i];
                float remaining = (float)(toast.ExpiresAt - now);
                float alpha = Mathf.Clamp01(remaining / 0.75f);

                if (toast.LeveledUpTo > 0)
                {
                    float cardH = 54f;
                    var r = new Rect(x, y, toastW, cardH);
                    Color gold = NativeUiTheme.Gold;
                    Color cyan = Hex("#3cf0ff");
                    Fill(r, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.94f * alpha));
                    Fill(r, NativeUiTheme.WithAlpha(gold, 0.16f * alpha));
                    Edges(r, NativeUiTheme.WithAlpha(cyan, 0.95f * alpha));
                    Edges(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f),
                        NativeUiTheme.WithAlpha(gold, 0.85f * alpha));
                    Fill(new Rect(r.x, r.y, 4f, r.height), NativeUiTheme.WithAlpha(gold, alpha));

                    lootMetaStyle.normal.textColor = NativeUiTheme.WithAlpha(cyan, alpha);
                    Label(new Rect(r.x + 12f, r.y + 6f, r.width - 20f, 14f), "★ PILOT LEVEL UP", lootMetaStyle);

                    lootNameStyle.normal.textColor = NativeUiTheme.WithAlpha(gold, alpha);
                    Label(new Rect(r.x + 12f, r.y + 20f, r.width - 20f, 18f),
                        "LEVEL " + toast.LeveledUpTo + " REACHED", lootNameStyle);

                    lootPerkStyle.normal.textColor = NativeUiTheme.WithAlpha(Ink, 0.90f * alpha);
                    Label(new Rect(r.x + 12f, r.y + 37f, r.width - 20f, 14f),
                        "Higher gear tiers & sector power unlocked", lootPerkStyle);

                    y += cardH + 8f;
                    continue;
                }

                var item = toast.Item;
                if (item == null) continue;

                bool relic = toast.IsRelic || (item["oneOfOne"]?.Type == JTokenType.Boolean && (bool)item["oneOfOne"]);
                Color rarCol = relic ? Hex("#3cf0ff") : RarityColor(item);
                string itemName = ReadHudString(item, "name", "Unknown Gear");
                string slot = ReadHudString(item, "slot", "gear").ToUpperInvariant();
                string rarity = ReadHudString(item, "rarity", relic ? "relic" : "common").ToUpperInvariant();
                int minLv = ReadHudInt(item, "minLevel", 1);

                string perkSummary = "";
                if (item["perks"] is JArray perks && perks.Count > 0)
                {
                    var parts = new List<string>(perks.Count);
                    for (int p = 0; p < perks.Count; p++)
                    {
                        if (perks[p] is JObject po)
                        {
                            string pn = ReadHudString(po, "name");
                            if (!string.IsNullOrEmpty(pn)) parts.Add(pn);
                        }
                    }
                    perkSummary = string.Join(" · ", parts);
                }

                float hCard = string.IsNullOrEmpty(perkSummary) ? 46f : 60f;
                var box = new Rect(x, y, toastW, hCard);
                Fill(box, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, (relic ? 0.95f : 0.88f) * alpha));
                if (relic)
                    Fill(box, NativeUiTheme.WithAlpha(rarCol, 0.14f * alpha));
                Edges(box, NativeUiTheme.WithAlpha(rarCol, (relic ? 0.98f : 0.85f) * alpha));
                if (relic)
                    Edges(new Rect(box.x + 1f, box.y + 1f, box.width - 2f, box.height - 2f),
                        NativeUiTheme.WithAlpha(rarCol, 0.70f * alpha));
                Fill(new Rect(box.x, box.y, relic ? 4f : 3f, box.height), NativeUiTheme.WithAlpha(rarCol, alpha));

                string header = relic
                    ? "★ 1-OF-1 RELIC · " + slot + (!string.IsNullOrEmpty(toast.Owner) ? " · " + toast.Owner : "")
                    : rarity + " · " + slot + " · LV " + minLv;
                lootMetaStyle.normal.textColor = NativeUiTheme.WithAlpha(rarCol, alpha);
                Label(new Rect(box.x + 11f, box.y + 5f, box.width - 18f, 14f), header, lootMetaStyle);

                lootNameStyle.normal.textColor = NativeUiTheme.WithAlpha(relic ? rarCol : Ink, alpha);
                Label(new Rect(box.x + 11f, box.y + 19f, box.width - 18f, 18f), itemName, lootNameStyle);

                if (!string.IsNullOrEmpty(perkSummary))
                {
                    lootPerkStyle.normal.textColor = NativeUiTheme.WithAlpha(Muted, alpha);
                    Label(new Rect(box.x + 11f, box.y + 38f, box.width - 18f, 18f), perkSummary, lootPerkStyle);
                }

                y += hCard + 8f;
            }
        }

        float TextWidth(string value, GUIStyle style)
        {
            if (string.IsNullOrEmpty(value)) return 0;
            measureContent.text = value;
            return NativeFonts.ForText(style, value).CalcSize(measureContent).x;
        }

        float TextHeight(string value, GUIStyle style, float width)
        {
            measureContent.text = value ?? "";
            return Mathf.Ceil(NativeFonts.ForText(style, value).CalcHeight(measureContent, width));
        }

        // Canvas fillText positions text by its baseline.
        static void Baseline(float x, float baseline, float width, string value, GUIStyle style,
            Color? color = null)
        {
            float height = style.fontSize * 1.6f;
            Color old = style.normal.textColor;
            if (color.HasValue) style.normal.textColor = color.Value;
            Label(new Rect(x - width / 2, baseline - style.fontSize * .36f - height / 2, width, height),
                value, style);
            style.normal.textColor = old;
        }

        static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Border(Rect r)
        {
            Fill(new Rect(r.x, r.y, r.width, 1), Line);
            Fill(new Rect(r.x, r.yMax - 1, r.width, 1), Line);
            Fill(new Rect(r.x, r.y, 1, r.height), Line);
            Fill(new Rect(r.xMax - 1, r.y, 1, r.height), Line);
        }

        static void Box(Rect r)
        {
            Fill(r, Panel);
            Border(r);
        }

        static void Label(Rect r, string value, GUIStyle style)
        {
            var actual = NativeFonts.ForText(style, value);
            // The cached fallback clone must follow tints changed on the source style.
            if (actual != style) actual.normal.textColor = style.normal.textColor;
            GUI.Label(r, value ?? "", actual);
        }

        void Gauge(float x, float y, float width, string name, string value, double fraction, Color color)
        {
            Label(new Rect(x, y, 52, 19.5f), name, text);
            float bar = width - 52 - 41.6f - 16;
            Fill(new Rect(x + 60, y + 5.25f, bar, 9), NativeUiTheme.SurfaceCard);
            Fill(
                new Rect(x + 60, y + 5.25f, bar * (float)Math.Max(0, Math.Min(1, fraction)), 9),
                color
            );
            Label(new Rect(x + width - 41.6f, y, 41.6f, 19.5f), value, number);
        }

        static Texture2D aaLineTexture;
        static readonly System.Collections.Generic.Dictionary<long, Texture2D> ringCache =
            new System.Collections.Generic.Dictionary<long, Texture2D>();

        static Texture2D GetAaLineTexture()
        {
            if (aaLineTexture) return aaLineTexture;
            const int h = 16;
            aaLineTexture = new Texture2D(1, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var px = new Color32[h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + .5f) / h;
                float edge = Mathf.Min(v, 1f - v);
                float a = Mathf.Clamp01(edge / 0.18f);
                a = a * a * (3f - 2f * a);
                px[y] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            aaLineTexture.SetPixels32(px);
            aaLineTexture.Apply(false, true);
            return aaLineTexture;
        }

        static void Stroke(Vector2 a, Vector2 b, Color c, float thickness = 1.5f)
        {
            var diff = b - a;
            if (diff.sqrMagnitude < .0001f)
                return;
            // Use anti-aliased line texture for diagonal strokes so lines never stair-step.
            bool axisAligned = Mathf.Abs(diff.x) < .01f || Mathf.Abs(diff.y) < .01f;
            Matrix4x4 saved = GUI.matrix;
            Color prev = GUI.color;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg, a);
            GUI.color = c;
            if (axisAligned)
            {
                GUI.DrawTexture(new Rect(a.x, a.y - thickness * .5f, diff.magnitude, thickness), Texture2D.whiteTexture);
            }
            else
            {
                float drawThick = thickness + 1.1f;
                GUI.DrawTexture(new Rect(a.x, a.y - drawThick * .5f, diff.magnitude, drawThick), GetAaLineTexture());
            }
            GUI.color = prev;
            GUI.matrix = saved;
        }

        static Texture2D GetRingTexture(float radius, float thickness, out float pad)
        {
            pad = Mathf.Max(2f, thickness + 1.5f);
            float worldDiam = (radius + pad) * 2f;
            // Supersample small/medium rings 2x for razor-sharp subpixel curves; cap large rings at 1024px.
            float oversample = worldDiam <= 220f ? 2f : worldDiam <= 520f ? 1.5f : 1f;
            int size = Mathf.Clamp(Mathf.CeilToInt(worldDiam * oversample), 32, 1024);
            // Round size to multiples of 8 so cache stays tiny and stable across minor resizes.
            size = ((size + 7) / 8) * 8;
            float strokePx = Mathf.Clamp(thickness * (size / Mathf.Max(1f, worldDiam)), 1.0f, size * 0.25f);
            float radiusRatio = radius / Mathf.Max(1f, worldDiam * 0.5f);
            int thickBucket = Mathf.RoundToInt(strokePx * 10f);
            int ratioBucket = Mathf.RoundToInt(radiusRatio * 1000f);
            long key = ((long)size << 32) | ((long)(thickBucket & 0xFFFF) << 16) | (uint)(ratioBucket & 0xFFFF);
            if (ringCache.TryGetValue(key, out var cachedTex) && cachedTex)
                return cachedTex;
            if (ringCache.Count >= 24)
            {
                foreach (var kv in ringCache)
                    if (kv.Value) Destroy(kv.Value);
                ringCache.Clear();
            }
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            float rPx = half * radiusRatio;
            float halfT = strokePx * 0.5f;
            const float aa = 1.15f;
            for (int y = 0; y < size; y++)
            {
                float dy = (y + 0.5f) - half;
                int row = y * size;
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) - half;
                    float dist = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - rPx);
                    float t = Mathf.Clamp01((halfT + aa * 0.5f - dist) / aa);
                    float a = t * t * (3f - 2f * t);
                    pixels[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            ringCache[key] = tex;
            return tex;
        }

        static void Ring(Vector2 p, float radius, Color color, int segments = 48, float thickness = 1.5f)
        {
            if (radius <= 0.5f || color.a <= 0.001f) return;
            var tex = GetRingTexture(radius, thickness, out float pad);
            float half = radius + pad;
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(p.x - half, p.y - half, half * 2f, half * 2f), tex);
            GUI.color = prev;
        }

        Texture2D discTexture;
        void Disc(float cx, float cy, float rx, float ry, Color color)
        {
            if (!discTexture)
            {
                const int size = 256;
                discTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                    { hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                var pixels = new Color32[size * size];
                float half = size * 0.5f;
                float rMax = half - 1.5f;
                for (int y = 0; y < size; y++)
                {
                    float dy = y + .5f - half;
                    int row = y * size;
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x + .5f - half;
                        float t = Mathf.Clamp01((rMax + 0.75f - Mathf.Sqrt(dx * dx + dy * dy)) / 1.5f);
                        float a = t * t * (3f - 2f * t);
                        pixels[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                    }
                }
                discTexture.SetPixels32(pixels);
                discTexture.Apply(false, true);
            }
            Color prev = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(cx - rx, cy - ry, rx * 2, ry * 2), discTexture);
            GUI.color = prev;
        }

        Texture2D radarPlateTexture;
        int radarPlateKeyW, radarPlateKeyH, radarPlateThemeRev = -1;

        void EnsureRadarPlate(float rad, float ry)
        {
            float pad = 4f;
            int keyW = Mathf.Clamp(Mathf.CeilToInt((rad + pad) * 4f), 256, 640);
            int keyH = Mathf.Clamp(Mathf.CeilToInt((ry + pad) * 4f), 160, 420);
            if (radarPlateTexture && radarPlateKeyW == keyW && radarPlateKeyH == keyH
                && radarPlateThemeRev == NativeUiTheme.Revision)
                return;
            if (radarPlateTexture) Destroy(radarPlateTexture);
            radarPlateKeyW = keyW;
            radarPlateKeyH = keyH;
            radarPlateThemeRev = NativeUiTheme.Revision;
            radarPlateTexture = new Texture2D(keyW, keyH, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            float cx = keyW * 0.5f, cy = keyH * 0.5f;
            float rxPx = cx * (rad / (rad + pad));
            float ryPx = cy * (ry / (ry + pad));
            float pxPerUnit = rxPx / Mathf.Max(1f, rad);
            float outerHalfT = Mathf.Max(1.0f, 1.35f * pxPerUnit * 0.5f);
            float innerHalfT = Mathf.Max(0.75f, 1.0f * pxPerUnit * 0.5f);
            float axisHalfT = Mathf.Max(0.65f, 0.9f * pxPerUnit * 0.5f);
            float tickLen = 4.5f * pxPerUnit;
            Color bgCol = NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, 0.72f);
            Color outerCol = NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, 0.58f);
            Color innerCol = NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.28f);
            Color axisCol = NativeUiTheme.WithAlpha(NativeUiTheme.Secondary, 0.20f);
            Color tickCol = NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.45f);
            var pixels = new Color32[keyW * keyH];
            const float aa = 1.25f;
            for (int y = 0; y < keyH; y++)
            {
                float dy = (y + 0.5f) - cy;
                int row = y * keyW;
                for (int x = 0; x < keyW; x++)
                {
                    float dx = (x + 0.5f) - cx;
                    float nx = dx / rxPx, ny = dy / ryPx;
                    float norm = Mathf.Sqrt(nx * nx + ny * ny);
                    // Exact analytical gradient-normalized signed distance to outer ellipse (uniform pixel stroke!)
                    float safeNorm = Mathf.Max(norm, 1e-4f);
                    float gx = nx / (rxPx * safeNorm);
                    float gy = ny / (ryPx * safeNorm);
                    float invGrad = 1f / Mathf.Max(Mathf.Sqrt(gx * gx + gy * gy), 1e-5f);
                    float sdOuter = (norm - 1f) * invGrad;
                    float sdInner = (norm - 0.5f) * invGrad;

                    // Translucent glass disc fill with subtle depth vignette
                    float insideT = Mathf.Clamp01((0.5f - sdOuter) / aa);
                    float insideA = insideT * insideT * (3f - 2f * insideT);
                    float radialTone = Mathf.Lerp(0.88f, 1.08f, Mathf.Clamp01(norm));
                    float r = bgCol.r * radialTone, g = bgCol.g * radialTone, b = bgCol.b * radialTone;
                    float a = bgCol.a * insideA;

                    void BlendOver(Color c, float mask)
                    {
                        float sa = c.a * mask;
                        if (sa <= 0.0005f) return;
                        float outA = sa + a * (1f - sa);
                        if (outA > 1e-5f)
                        {
                            r = (c.r * sa + r * a * (1f - sa)) / outA;
                            g = (c.g * sa + g * a * (1f - sa)) / outA;
                            b = (c.b * sa + b * a * (1f - sa)) / outA;
                        }
                        a = outA;
                    }

                    // Crosshair axes clipped cleanly inside the outer ellipse
                    if (insideA > 0.01f)
                    {
                        float dAxis = Mathf.Min(Mathf.Abs(dx), Mathf.Abs(dy));
                        float axT = Mathf.Clamp01((axisHalfT + aa * 0.5f - dAxis) / aa);
                        float axA = axT * axT * (3f - 2f * axT) * insideA;
                        BlendOver(axisCol, axA);

                        // Inner 50% range ellipse
                        float inT = Mathf.Clamp01((innerHalfT + aa * 0.5f - Mathf.Abs(sdInner)) / aa);
                        float inA = inT * inT * (3f - 2f * inT);
                        BlendOver(innerCol, inA);

                        // Subtle 45-degree cardinal/intercardinal rim ticks
                        if (sdOuter < 0f && sdOuter > -tickLen)
                        {
                            float ang = Mathf.Atan2(ny, nx);
                            float sector = Mathf.Abs(Mathf.Repeat(ang + Mathf.PI / 8f, Mathf.PI / 4f) - Mathf.PI / 8f);
                            float arcDist = sector * Mathf.Min(rxPx, ryPx);
                            float tkT = Mathf.Clamp01((axisHalfT + aa * 0.5f - arcDist) / aa);
                            float tkA = tkT * tkT * (3f - 2f * tkT) * insideA;
                            BlendOver(tickCol, tkA);
                        }
                    }

                    // Crisp anti-aliased outer ellipse rim
                    float outT = Mathf.Clamp01((outerHalfT + aa * 0.5f - Mathf.Abs(sdOuter)) / aa);
                    float outA2 = outT * outT * (3f - 2f * outT);
                    BlendOver(outerCol, outA2);

                    pixels[row + x] = new Color32(
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(r) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(g) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(b) * 255f),
                        (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f)
                    );
                }
            }
            radarPlateTexture.SetPixels32(pixels);
            radarPlateTexture.Apply(false, true);
        }

        void Radar(Game game, float cx, float cy, float width)
        {
            // _partB.js radar(): R0=min(78,W*.09); range=800; -Z forward.
            float rad = Mathf.Min(78, width * .09f),
                ry = rad * .6f;
            EnsureRadarPlate(rad, ry);
            float pad = 4f;
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cx - rad - pad, cy - ry - pad, (rad + pad) * 2f, (ry + pad) * 2f), radarPlateTexture);
            FlightState s = game.Predictor.State;
            Q4 q = s.Rotation;
            Q4 inv = new Q4(-q.X, -q.Y, -q.Z, q.W);
            if (ArenaCurrent(game) && game.Matches.Mode == "dom" && game.LocalAlive
                && game.Matches.Beacons != null && game.Matches.Beacons.Count == 3)
            {
                for (int i = 0; i < 3; i++)
                {
                    ArenaPresentation.Radar(ArenaPresentation.Positions[i], s.Position, q,
                        cx, cy, width, out double bx, out double by, out double baseY);
                    float xx = (float)bx, yy = (float)by;
                    Color color = RuntimeColor(ArenaPresentation.Look(game.Matches.Beacons[i], game.Matches.Team));
                    Stroke(new Vector2(xx, (float)baseY), new Vector2(xx, yy), color * .7f);
                    arenaBeacon.normal.textColor = color;
                    Label(new Rect(xx - 10, yy - 8, 20, 18), arenaLetters[i], arenaBeacon);
                }
            }
            double frameSeconds = 0;
            bool sourceRadar = app.View != null && app.View.TryHudFrame(game, out frameSeconds);
            int selectedId = sourceRadar && TryTargetShip(game, app.TargetFrame, out var selectedShip)
                ? selectedShip.Id : -1;
            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You) continue;
                V3 position;
                Color tint = Muted;
                float markerSize = 4;
                if (sourceRadar)
                {
                    if (!ProjectedHudCues.TryActor(game, pair.Key, frameSeconds,
                        out _, out var pose, out bool enemy)) continue;
                    position = pose.P;
                    tint = enemy ? Enemy : Ally;
                    if (selectedId == pair.Key) markerSize = 6;
                }
                else
                {
                    var ship = pair.Value;
                    if (ship == null || ship.Hidden) continue;
                    var pose = ship.Pose(Time.realtimeSinceStartupAsDouble);
                    if (pose == null || !pose.Alive) continue;
                    position = pose.P;
                    if (game.Ships.TryGetValue(game.You, out var viewer))
                    {
                        bool enemy = ship.Team != viewer.Team;
                        if (enemy && (!ship.SnapshotFlags.HasValue || (ship.SnapshotFlags.Value & 4096) != 0)) continue;
                        tint = enemy ? Enemy : Ally;
                    }
                }
                V3 v = inv.Rotate(position - s.Position) / 800;
                double length = Math.Sqrt(v.X * v.X + v.Z * v.Z);
                if (length > 1)
                {
                    v.X /= length;
                    v.Z /= length;
                    v.Y = Math.Max(-1, Math.Min(1, v.Y)) * .4;
                }
                float x = cx + (float)v.X * rad,
                    y = cy + (float)v.Z * ry - (float)v.Y * rad * .8f;
                var stem = tint;
                stem.a *= .7f;
                Stroke(new Vector2(x, cy + (float)v.Z * ry), new Vector2(x, y), stem, 1);
                float dotR = markerSize * 0.58f;
                Disc(x, y, dotR, dotR, tint);
                if (selectedId == pair.Key) Ring(new Vector2(x, y), dotR + 2.5f, tint, 24, 1.1f);
            }
            // Original radar() squares: source turret poses, not owner ships or cooldowns.
            if ((sourceRadar || !CompetitiveMatchState.Arena(game.Sector))
                && ArenaTurretPresentation.CanShow(game.Matches, game, app.IsOverlayOpen))
                for (int i = 0; i < game.Turrets.Count; i++)
                {
                    var u = game.Turrets[i];
                    if (!ArenaTurretPresentation.CurrentOwner(u, game)) continue;
                    ArenaPresentation.Radar(u.Position, s.Position, q, cx, cy, width,
                        out double tx, out double ty, out _);
                    Disc((float)tx, (float)ty, 1.8f, 1.8f,
                        u.Team == game.TurretViewerTeam ? Ally : Enemy);
                }
            if (game.Sector == "tut" && game.Tutorial != null && game.Tutorial.Active && game.Tutorial.Step == 0
                && app.View != null)
            {
                // Tutorial target dot, through the same projected ship-relative plot.
                V3 t = game.Tutorial.Marker;
                ArenaPresentation.Radar(t, s.Position, q, cx, cy, width, out double mx, out double my, out _);
                Disc((float)mx, (float)my, 3.2f, 3.2f, Color.white);
            }
            // Own-ship arrow: (0,-5) (4,3) (-4,3).
            if (!arrowTexture) BuildArrowTexture();
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(-90, new Vector2(cx, cy - 1));
            GUI.DrawTexture(new Rect(cx - 4, cy - 5, 8, 8), arrowTexture);
            GUI.matrix = saved;
        }

        void DrawArenaTurrets(Game game, float scale, float width, float height)
        {
            if (!ArenaTurretPresentation.CanShow(game.Matches, game, app.IsOverlayOpen)
                || app.View == null || !app.View.TryHudFrame(game, out _)) return;
            var camera = app.View.FlightCamera;
            if (!camera) return;
            for (int i = 0; i < game.Turrets.Count; i++)
            {
                var u = game.Turrets[i];
                if (!ArenaTurretPresentation.CurrentOwner(u, game)) continue;
                Vector3 world = app.View.Relative(u.Position);
                Vector3 point = camera.WorldToScreenPoint(world);
                float x = point.x / scale, y = height - point.y / scale;
                if (point.z <= 1 || x < 0 || x > width || y < 0 || y > height) continue;
                double distance = Vector3.Distance(world, camera.transform.position);
                if (distance <= 0 || double.IsNaN(distance) || double.IsInfinity(distance)) continue;
                float size = (float)ArenaTurretPresentation.MarkerSize(distance), half = size * .5f;
                Color color = u.Team == game.TurretViewerTeam ? Ally : Enemy;
                Stroke(new Vector2(x-half,y-half), new Vector2(x+half,y-half), color, 1.4f);
                Stroke(new Vector2(x+half,y-half), new Vector2(x+half,y+half), color, 1.4f);
                Stroke(new Vector2(x+half,y+half), new Vector2(x-half,y+half), color, 1.4f);
                Stroke(new Vector2(x-half,y+half), new Vector2(x-half,y-half), color, 1.4f);
                Fill(new Rect(x-half, y+half+3, size*(float)u.Health, 2), color);
                if (distance < 700)
                {
                    arenaTurret.normal.textColor = color;
                    int seconds = Mathf.Clamp((int)Math.Ceiling(u.Seconds), 0, 20);
                    Baseline(x, y - half - 4, 108, turretLabels[seconds], arenaTurret);
                }
            }
        }

        void Reticle(float cx, float cy)
        {
            var white = NativeUiTheme.WithAlpha(NativeUiTheme.Ink, .94f);
            var centerDot = NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .92f);
            Ring(new Vector2(cx, cy), 15f, white, 64, 1.5f);
            Disc(cx, cy, 1.6f, 1.6f, centerDot);
            Stroke(new Vector2(cx - 27, cy), new Vector2(cx - 20, cy), white, 1.5f);
            Stroke(new Vector2(cx + 20, cy), new Vector2(cx + 27, cy), white, 1.5f);
            Stroke(new Vector2(cx, cy - 27), new Vector2(cx, cy - 20), white, 1.5f);
            Stroke(new Vector2(cx, cy + 20), new Vector2(cx, cy + 27), white, 1.5f);
        }

        // Browser-local advisory only. Never show a fabricated shield, damage percentage,
        // lock or lead when their accepted/source-local inputs are absent.
        static Color TargetPanel => NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .92f);
        static Color TargetBright => NativeUiTheme.Gold;
        static Color TargetLock => NativeUiTheme.Danger;
        static Color TargetBar => NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .75f);

        // Original bracket() uses 1.4px unless this is the locally selected P.tgt.
        static void Corners(Vector2 p, float s, Color color, bool selected = true)
        {
            float k = (float)TargetHudGeometry.CornerLength(s);
            // Original bracket() traces three sides at all four corners, thick for P.tgt.
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                {
                    var outer = p + new Vector2(sx * s, sy * s);
                    Stroke(p + new Vector2(sx * s, sy * (s - k)), outer, color, selected ? 2.4f : 1.4f);
                    Stroke(outer, p + new Vector2(sx * (s - k), sy * s), color, selected ? 2.4f : 1.4f);
                }
        }

        static bool IsLockedBy(ThreatHud threat, int id)
        {
            var list = threat?.LockedBy;
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i] == id) return true;
            return false;
        }

        // The original draws every admitted visible actor, not only the selected one.
        // A snapshot flag is latest-row evidence, never inferred from a pose or a name.
        void DrawProjectedShips(Game game, float scale, float w, float h)
        {
            if (!ProjectedCuesActive || !app.View.TryHudFrame(game, out double now)) return;
            if (game.Sector == "tut" && game.Tutorial?.Active == true && game.Tutorial.Step < 2) return;
            // Bound identity-scoped display caches across long respawn/rejoin sessions.
            if (allyLabels.Count > 64) allyLabels.Clear();
            if (capitalLabels.Count > 64) capitalLabels.Clear();
            var cam = app.View.FlightCamera;
            var frame = app.TargetFrame;
            int selectedId = TryTargetShip(game, frame, out var selected) ? selected.Id : -1;
            bool checkLockRing = game.Sector != "tut" && game.Threat?.LockedBy != null && game.Threat.LockedBy.Count > 0;
            foreach (var pair in game.Ships)
            {
                if (!ProjectedHudCues.TryActor(game, pair.Key, now, out var ship, out var pose,
                    out bool enemy) || !TargetHudGeometry.TryRadius(ship.Hull, out _)) continue;
                Vector3 world = app.View.Relative(pose.P);
                Vector3 point = cam.WorldToScreenPoint(world);
                double x = point.x / scale, y = h - point.y / scale;
                double distance = Vector3.Distance(cam.transform.position, world);
                bool selectedHere = pair.Key == selectedId;
                bool lkr = checkLockRing && IsLockedBy(game.Threat, pair.Key);
                Color color = !enemy ? Ally : (ship.SnapshotFlags.Value & 512) != 0 ? TargetBright : Enemy;
                // Make real human players unmistakably visible across the sector with a bright beacon diamond + distance tag.
                if (ship.Human == true && !enemy && !selectedHere && ship.Name != null)
                {
                    int pMeters = TargetHudGeometry.DistanceLabel(distance);
                    Color playerCol = new Color(0.32f, 0.96f, 1f, 1f);
                    Mark(world, "◆ " + ship.Name + " · " + pMeters + " m", playerCol, capitalText, cam, scale, w, h);
                }
                if (TargetHudGeometry.TryBracket(ship.Hull, distance, point.z, x, y, w, h,
                    out double halfSize))
                {
                    var p = new Vector2((float)x, (float)y);
                    if (!selectedHere) Corners(p, (float)halfSize, color, false);
                    // Original drawHUD: only typed positive row21, selected or >=150cr.
                    // TryActor above already enforces current identity/spawn, life,
                    // hidden/engine-off and this frame's projected pose clock.
                    if (ArenaPresentation.CarryVisible(ship.HudCarryValue, selectedHere))
                    {
                        if (carryLabels.Count > 128) carryLabels.Clear();
                        if (!carryLabels.TryGetValue(ship, out var label))
                            carryLabels[ship] = label = new NameCache { Meters = -1 };
                        if (label.Meters != ship.HudCarryValue.Value)
                        {
                            label.Meters = ship.HudCarryValue.Value;
                            label.Text = "carrying " + ship.HudCarryValue.Value + " cr";
                        }
                        Baseline(p.x, p.y + (float)halfSize + 28, 200, label.Text, carryingText);
                    }
                    if (lkr)
                    {
                        var lockColor = TargetLock;
                        lockColor.a = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 14f);
                        Ring(p, (float)halfSize * 1.5f + 4f, lockColor, 48, 2f);
                    }
                    // The selected bracket, bar, text and local diamond belong to TargetReadout.
                    if (enemy && !selectedHere && TargetHudGeometry.TryBars(ship.HudShield,
                        ship.HudHp, ship.ShieldMax, ship.HpMax, ship.HudLimitsKnown,
                        out double shield, out double hull))
                        EnemyBars(p, (float)halfSize, (float)shield, (float)hull, color);
                    else if (!enemy && ship.Human == true && ship.Name != null && distance < 450)
                    {
                        if (!allyLabels.TryGetValue(ship, out var cachedName))
                            allyLabels[ship] = cachedName = new NameCache();
                        if (cachedName.Name != ship.Name)
                        {
                            cachedName.Name = ship.Name;
                            cachedName.Text = ship.Name + " ◆";
                        }
                        bool isPartyMember = NativePartyHud.IsPartyMember(game, ship.Name);
                        // Source ally label has alpha .8 and y=SP.y+sz+13. Party members use fixed theme-independent emerald-mint.
                        GUI.color = new Color(1, 1, 1, isPartyMember ? .95f : .8f);
                        Baseline(p.x, p.y + (float)halfSize + 13, 260, cachedName.Text, isPartyMember ? partyText : allyText);
                        GUI.color = Color.white;
                    }
                }
                else if (enemy)
                {
                    Vector3 camera = cam.transform.InverseTransformPoint(world);
                    DrawEdge(camera.x, camera.y, w, h, lkr ? TargetLock : color, lkr ? 1.25f : selectedHere ? 1f : .75f, null, null);
                }
            }
        }

        static void EnemyBars(Vector2 p, float size, float shield, float hull, Color color)
        {
            float width = Mathf.Max(34, size * 2);
            Fill(new Rect(p.x - width / 2, p.y - size - 12, width, 6), TargetBar);
            Fill(new Rect(p.x - width / 2, p.y - size - 12, width * shield, 2.5f), ShieldColor);
            Fill(new Rect(p.x - width / 2, p.y - size - 8.5f, width * hull, 2.5f), color);
        }

        // Shared original labelSlot collision for projected/edge gate and capital labels.
        float Slot(float x, float y, float width)
        {
            for (int i = 0; i < 8; i++)
            {
                bool collide = false;
                for (int j = 0; j < projectedLabelCount; j++)
                    if (ProjectedHudCues.LabelsOverlap(x, y, width,
                        projectedLabels[j].X, projectedLabels[j].Y, projectedLabels[j].Width))
                    { collide = true; break; }
                if (!collide) break;
                y += 18;
            }
            if (projectedLabelCount < projectedLabels.Length)
                projectedLabels[projectedLabelCount++] = new HudCollisionLayout.Box(x, y, width, 0);
            return y;
        }

        float LabelWidth(string label, GUIStyle style, float w)
        {
            measureContent.text = label;
            // Actual installed Chakra font, not a per-Repaint GUIContent allocation.
            return Mathf.Min(style.CalcSize(measureContent).x, w - 64);
        }

        void Mark(Vector3 world, string label, Color color, GUIStyle style,
            Camera cam, float scale, float w, float h, bool arrow = true)
        {
            if (label == null) return;
            Vector3 point = cam.WorldToScreenPoint(world);
            float x = point.x / scale, y = h - point.y / scale;
            if (!float.IsNaN(x) && !float.IsNaN(y)
                && ProjectedHudCues.TryMark(x, y, point.z, w, h))
            {
                var p = new Vector2(x, y);
                Stroke(p + new Vector2(0, -9), p + new Vector2(9, 0), color);
                Stroke(p + new Vector2(9, 0), p + new Vector2(0, 9), color);
                Stroke(p + new Vector2(0, 9), p + new Vector2(-9, 0), color);
                Stroke(p + new Vector2(-9, 0), p + new Vector2(0, -9), color);
                float width = LabelWidth(label, style, w);
                float tx = (float)ProjectedHudCues.Clamp(x, width / 2 + 12, w - width / 2 - 12);
                int slotIndex = projectedLabelCount;
                float ty = Slot(tx, y - 16, width);
                bool gate = style == gateText || style == gateDanger || style == routeText;
                if (gate) ty = (float)HudCollisionLayout.SafeGateSlot(tx, ty, width, w, h,
                    app.View.Cockpit, gameHubForGateLabels, projectedLabels, slotIndex);
                if (gate && slotIndex < projectedLabelCount)
                    projectedLabels[slotIndex] = new HudCollisionLayout.Box(tx, ty, width, 0);
                Fill(new Rect(tx - width / 2 - 5, ty - 14, width + 10, 20),
                    NativeUiTheme.WithAlpha(NativeUiTheme.Surface, gate ? .96f : .86f));
                Baseline(tx, ty, width, label, style, color);
            }
            else if (arrow)
            {
                Vector3 local = cam.transform.InverseTransformPoint(world);
                DrawEdge(local.x, local.y, w, h, color, .9f, label, style);
            }
        }

        void DrawProjectedGates(Game game, float scale, float w, float h)
        {
            if (!ProjectedCuesActive) return;
            var nav = app.NavigationForCues;
            if (nav == null || !nav.Matches(game.World, game.Sector)) return;
            var cam = app.View.FlightCamera;
            projectedLabelCount = 0;
            gameHubForGateLabels = game.Predictor.State.Hub;
            // Original capital marker precedes gate marks; same accepted scoped pose.
            if (app.View.TryHudFrame(game, out double now))
                foreach (var pair in game.Ships)
                {
                    if (!ProjectedHudCues.TryActor(game, pair.Key, now, out var ship,
                        out var pose, out _) || ship.Name == null
                        || (ship.Npc != "guardian" && ship.Npc != "dreadnought")) continue;
                    double distance = (pose.P - game.Predictor.State.Position).Length;
                    if (double.IsNaN(distance) || double.IsInfinity(distance)) continue;
                    int meters = TargetHudGeometry.DistanceLabel(distance);
                    if (!capitalLabels.TryGetValue(ship, out var cachedName))
                        capitalLabels[ship] = cachedName = new NameCache { Meters = -1 };
                    if (cachedName.Name != ship.Name || cachedName.Meters != meters)
                    {
                        cachedName.Name = ship.Name; cachedName.Meters = meters;
                        cachedName.Text = ship.Name + " · " + meters + " m";
                    }
                    bool hostile = ship.Npc == "dreadnought";
                    Mark(app.View.Relative(pose.P), cachedName.Text, hostile ? Enemy : Ally,
                        hostile ? targetCenterEnemy : capitalText, cam, scale, w, h);
                }
            // Browser havenGuidance mark; the Haven gate mark is suppressed while the route is active.
            bool havenRoute = DrawHavenRouteMark(game, cam, scale, w, h);
            for (int i = 0; i < nav.Gates.Count; i++)
            {
                var gate = nav.Gates[i];
                if (havenRoute && gate.Destination == "haven") continue;
                double distance = (gate.Position - game.Predictor.State.Position).Length;
                if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0) continue;
                int meters = TargetHudGeometry.DistanceLabel(distance);
                if (gateLabels[i] == null || gateMeters[i] != meters || gateNames[i] != gate.Destination)
                {
                    gateNames[i] = gate.Destination; gateMeters[i] = meters;
                    gateLabels[i] = SectorNavigation.GateLabel(gate.Destination, distance);
                }
                bool danger = gate.Destination == "rim";
                bool grand = gate.Destination == "quarry";
                Color gateCol = gate.Destination == "greenhouse" ? SectorGateVisual.GreenhouseBeacon
                    : gate.Destination == "gravlab" ? SectorGateVisual.GravityBeacon
                    : danger ? GateRed : grand ? RouteColor : GateBlue;
                Mark(app.View.Relative(gate.Position), gateLabels[i],
                    gateCol, danger ? gateDanger : grand ? routeText : gateText,
                    cam, scale, w, h);
            }
            // Follow the actual streamed carrier. Clear the reticle when close
            // enough to aim for the glowing hangar without a waypoint.
            if (game.Sector == "gravlab")
                foreach (var body in game.World.Bodies)
                {
                    if (body.SourceKind != "hulk") continue;
                    double distance = (body.Position - game.Predictor.State.Position).Length;
                    if (distance > body.Radius + 95)
                    {
                        int meters = TargetHudGeometry.DistanceLabel(distance);
                        if (carrierMeters != meters)
                        {
                            carrierMeters = meters;
                            carrierLabel = "Meridian · Derelict carrier · " + meters + " m";
                        }
                        Mark(app.View.Relative(body.Position), carrierLabel, GateBlue, gateText, cam, scale, w, h);
                    }
                    break;
                }
            if (game.Sector == "greenhouse")
            {
                if (!game.GardenDocked)
                    Mark(app.View.Relative(new V3()), "AUTO-DOCK · FLY TO CENTRE", SectorGateVisual.GreenhouseBeacon,
                        routeText, cam, scale, w, h);
                else if (app.View != null)
                {
                    float width = Mathf.Min(w - 16f, 500f);
                    GUI.Label(new Rect((w - width) * .5f, h - 128f, width, 30f),
                        "DOCKED  ·  [J / A] BIO-LAB  ·  " + app.InputCardHint("gear") + " RETURN TO HUB", routeText);
                }
            }
            DrawGasCloudMark(game, cam, scale, w, h);
            DrawScoopMarks(game, cam, scale, w, h);
            DrawPeachFieldMarks(game, cam, scale, w, h);
            DrawTutorialMark(game, cam, scale, w, h);
            DrawWreckMarks(game, cam, scale, w, h);
        }

        // Browser: "Wreck · N items · d m" for wrecks/containers within 600 m (no edge arrow).
        void DrawWreckMarks(Game game, Camera cam, float scale, float w, float h)
        {
            if (game.Sector == "hub" || !game.SalvageWorldCurrent()) return;
            var from = game.Predictor.State.Position;
            foreach (var wreck in game.Salvage.Wrecks)
            {
                double d = (wreck.Position - from).Length;
                if (!HudWorldMarks.WreckVisible(d)) continue;
                if (wreck.Drop)
                {
                    string label = (string.IsNullOrEmpty(wreck.DropName) ? "Loot Drop" : wreck.DropName)
                        + " · " + Math.Round(d) + " m";
                    Mark(app.View.Relative(wreck.Position), label,
                        NativeSalvageView.RarityColor(wreck.Rarity), gateText, cam, scale, w, h, false);
                }
                else
                {
                    Mark(app.View.Relative(wreck.Position), HudWorldMarks.WreckLabel(wreck.Items, d),
                        WreckColor, gateText, cam, scale, w, h, false);
                }
            }
        }
        static Color WreckColor => NativeUiTheme.Gold;

        // Browser havenGuidance: first-outing route marker (HAVEN ROUTE n/3 · label · d m).
        readonly FirstOutingRoute havenRoute = new FirstOutingRoute();
        // Fixed green Haven Route marker — stays green across all UI themes.
        static readonly Color RouteColor = new Color(0.28f, 0.96f, 0.56f, 1f);
        bool DrawHavenRouteMark(Game game, Camera cam, float scale, float w, float h)
        {
            var card = FirstOutingGuide.From(game.Station.GuideProfile, game.Sector);
            var hint = havenRoute.Advance(game.World, game.Generation, game.MatchMid, game.WorldEpoch,
                game.Predictor.Spawn, game.Sector, game.LocalAlive, true, card?.Destination,
                game.Predictor.State.Position);
            if (hint == null) return false;
            Mark(app.View.Relative(hint.Position),
                "HAVEN ROUTE " + hint.Step + "/3 · " + hint.Label + " · " + hint.Distance + " m",
                RouteColor, routeText, cam, scale, w, h);
            return true;
        }

        // True when the shared pocket's host voxel has been mined away (browser G.mined check).
        bool RockCellMined(Game game, int rock, int support)
        {
            foreach (var body in game.World.Bodies)
            {
                var field = body.Field;
                if (field == null || field.FieldId != rock) continue;
                try { return field.IsRemoved(support); } catch (Exception) { return false; }
            }
            return false;
        }

        // Browser peachFieldMarkers: tagged trail creature, own pocket and the nearest shared mark.
        static Color PeachColor => NativeUiTheme.Gold;
        static Color PeachMarkColor => NativeUiTheme.AccentSoft;
        static Color PeachOverhangColor => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Hex("#ff7ad1") : NativeUiTheme.AccentHover;
        void PeachLabel(string name, Vector3 world, Color color, Camera cam, float scale, float w, float h)
        {
            int meters = TargetHudGeometry.DistanceLabel(Vector3.Distance(cam.transform.position, world));
            Mark(world, name + " · " + meters + " m", color, gateText, cam, scale, w, h);
        }
        void DrawPeachFieldMarks(Game game, Camera cam, float scale, float w, float h)
        {
            var f = game.Fishing;
            if (f == null || game.Sector != "haven" || !game.LocalAlive || !game.FishingScopeCurrent()) return;
            if (f.Trail != null && f.TrailTag != null)
            {
                if (app.PeachskipField != null && app.PeachskipField.TryCreaturePosition(out var at))
                    PeachLabel("Tagged Peachskip", at, PeachColor, cam, scale, w, h);
            }
            else if (f.Pocket.HasValue)
                PeachLabel("Sheltered pocket", app.View.Relative(f.Pocket.Value), PeachColor, cam, scale, w, h);
            else if (app.FishingToolMode && game.FishingRigFitted && f.OfferedTag == null
                && (game.Fishing.Phase.Snapshot == null
                    || game.Fishing.Phase.Snapshot.Phase == Qub3.Native.FishingPolicy.FishingPhase.Ended))
            {
                // Browser "Haven overhang": nearest unmined site, only once Peachskip is hookable.
                var facts = FishingProfileFacts.Read(game.Station.Profile);
                if (facts.FishingXp.HasValue && facts.FishingXp.Value >= 0)
                {
                    int level = Qub3.Native.FishingPolicy.FishingCatalog.LevelOf(facts.FishingXp.Value);
                    double bestSite = double.MaxValue; V3 puff = default; bool found = false;
                    var from = game.Predictor.State.Position;
                    foreach (var site in f.PeachSites)
                    {
                        if (RockCellMined(game, site.Rock, site.Support)) continue;
                        double d = (site.Puff - from).Length;
                        if (d < bestSite) { bestSite = d; puff = site.Puff; found = true; }
                    }
                    if (HudWorldMarks.OverhangVisible(true, level,
                        Qub3.Native.FishingPolicy.FishingCatalog.FishById["haven_peachskip"].Level, found, false, false, bestSite))
                        Mark(app.View.Relative(puff), HudWorldMarks.OverhangLabel(bestSite), PeachOverhangColor,
                            gateText, cam, scale, w, h);
                }
            }
            Vector3 camPos = cam.transform.position, bestWorld = default; string by = null; float best = float.MaxValue;
            foreach (var mark in f.Marks.Values)
            {
                if (!(mark["p"] is Newtonsoft.Json.Linq.JArray a) || a.Count != 3) continue;
                if (RockCellMined(game, (int)mark["rock"], (int)mark["support"])) continue;
                var world = app.View.Relative(new V3((double)a[0], (double)a[1], (double)a[2]));
                float d = (world - camPos).sqrMagnitude;
                if (d >= best) continue;
                best = d; bestWorld = world; by = (string)mark["by"] ?? "pilot";
            }
            if (by != null) PeachLabel("Pocket · " + by, bestWorld, PeachMarkColor, cam, scale, w, h);
        }

        // Browser: "Tutorial · Nm" beside the glowing ring during lesson step 0.
        void DrawTutorialMark(Game game, Camera cam, float scale, float w, float h)
        {
            var t = game.Tutorial;
            if (game.Sector != "tut" || t == null || !t.Active || t.Step != 0) return;
            PeachLabel("Tutorial", app.View.Relative(t.Marker), Color.white, cam, scale, w, h);
        }

        // At most three distinct materials in a sector. Keep the marker on the cloud
        // center, but show distance to the boundary where the pilot can start skimming.
        struct ScoopMark
        {
            public string Name, Label;
            public V3 Position;
            public double Distance;
            public int Meters;
        }
        readonly ScoopMark[] scoopMarks = new ScoopMark[3];

        void DrawScoopMarks(Game game, Camera cam, float scale, float w, float h)
        {
            if (!game.ScoopFlight || !game.FuelScoopFitted) return;
            var clouds = game.World.Clouds;
            if (clouds == null) return;
            var from = game.Predictor.State.Position;
            int count = 0;
            for (int i = 0; i < clouds.Count; i++)
            {
                if (!game.TryScoopCloud(clouds[i], out var pos, out double radius, out string name)) continue;
                double distance = (pos - from).Length - radius;
                if (double.IsNaN(distance) || double.IsInfinity(distance)) continue;
                int slot = 0;
                while (slot < count && scoopMarks[slot].Name != name) slot++;
                if (slot == scoopMarks.Length) continue;
                ref var mark = ref scoopMarks[slot];
                if (slot == count)
                {
                    count++;
                    if (mark.Name != name) { mark.Name = name; mark.Label = null; }
                }
                else if (distance >= mark.Distance) continue;
                mark.Distance = distance;
                mark.Position = pos;
            }
            for (int i = 0; i < count; i++)
            {
                ref var mark = ref scoopMarks[i];
                if (mark.Distance < 0) continue; // the prompt identifies the active cloud
                int meters = Math.Max(1, TargetHudGeometry.DistanceLabel(mark.Distance));
                if (mark.Label == null || mark.Meters != meters)
                {
                    mark.Meters = meters;
                    mark.Label = mark.Name + " · " + meters + " m";
                }
                Color tint = mark.Name == "H2O" ? Ally : mark.Name == "Nitrogen" ? ShieldColor : GasCloudColor;
                Mark(app.View.Relative(mark.Position), mark.Label, tint, gateText, cam, scale, w, h);
            }
        }

        // Browser: with a fishing rig in tool mode outside the Hub, mark the nearest gas cloud.
        int gasMeters = -1; string gasLabel, gasMaterial;
        static Color GasCloudColor => NativeUiTheme.AccentSoft;
        void DrawGasCloudMark(Game game, Camera cam, float scale, float w, float h)
        {
            if (game.Sector == "hub" || (!game.FuelScoopFitted && (!app.FishingToolMode || !game.FishingRigFitted))) return;
            var clouds = game.World?.Clouds;
            if (clouds == null) return;
            var from = game.Predictor.State.Position;
            double best = double.MaxValue; V3 bestPos = default; string nearestGas = null;
            foreach (var token in clouds)
            {
                if (!(token is Newtonsoft.Json.Linq.JObject c) || !(c["p"] is Newtonsoft.Json.Linq.JArray a) || a.Count != 3) continue;
                var p = new V3((double)a[0], (double)a[1], (double)a[2]);
                double d = (p - from).Length;
                if (!(d < best)) continue;
                best = d; bestPos = p; nearestGas = (string)c["gasName"] ?? "Gas cloud";
            }
            if (nearestGas == null) return;
            int meters = TargetHudGeometry.DistanceLabel(best);
            if (nearestGas != gasMaterial || meters != gasMeters)
            {
                gasMaterial = nearestGas; gasMeters = meters; gasLabel = nearestGas + " · " + meters + " m";
            }
            Mark(app.View.Relative(bestPos), gasLabel, GasCloudColor, gateText, cam, scale, w, h);
        }

        void DrawEdge(double cx, double cy, float w, float h, Color color, float alpha,
            string label, GUIStyle style)
        {
            if (!ProjectedHudCues.TryEdge(cx, cy, w, h, out double ex,
                out double ey, out double angle)) return;
            if (!arrowTexture) BuildArrowTexture();
            var pivot = new Vector2((float)ex, (float)ey);
            Matrix4x4 saved = GUI.matrix;
            Color savedColor = GUI.color;
            GUIUtility.RotateAroundPivot((float)(angle * Mathf.Rad2Deg), pivot);
            color.a = Mathf.Clamp01(alpha);
            GUI.color = color;
            // Source triangle vertices (10,0),(-6,-7),(-6,7) in local CSS px.
            GUI.DrawTexture(new Rect(pivot.x - 6, pivot.y - 7, 16, 14), arrowTexture);
            GUI.color = savedColor;
            GUI.matrix = saved;
            if (label == null || style == null) return;
            // edgeArrow explicitly switches to bold 12px Chakra; projected mark
            // labels remain regular 12px. Reuse pooled variants per source tint.
            var edgeStyle = style == arenaNav ? arenaEdge : style == gateText || style == routeText ? edgeBlue : style == gateDanger ? edgeDanger
                : style == capitalText ? edgeAlly : edgeEnemy;
            float width = LabelWidth(label, edgeStyle, w);
            float x = (float)ProjectedHudCues.ArrowLabelX(ex, angle, width, w);
            int slotIndex = projectedLabelCount;
            float y = Slot(x, (float)ProjectedHudCues.ArrowLabelY(ey, angle, h), width);
            bool gate = style == gateText || style == gateDanger || style == routeText;
            if (gate) y = (float)HudCollisionLayout.SafeGateSlot(x, y, width, w, h,
                app.View.Cockpit, gameHubForGateLabels, projectedLabels, slotIndex);
            if (gate && slotIndex < projectedLabelCount)
                projectedLabels[slotIndex] = new HudCollisionLayout.Box(x, y, width, 0);
            Fill(new Rect(x - width / 2 - 4, y - 13, width + 8, 18),
                NativeUiTheme.WithAlpha(NativeUiTheme.Surface, gate ? .96f : .85f));
            color.a = 1;
            Baseline(x, y, width, label, edgeStyle, color);
        }

        void BuildArrowTexture()
        {
            const int w = 64, h = 56;
            arrowTexture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.DontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[w * h];
            // Smooth 4x supersampled anti-aliased triangle matching source vertices (10,0), (-6,-7), (-6,7).
            Vector2 p0 = new Vector2(w - 2f, h * 0.5f);
            Vector2 p1 = new Vector2(2f, 2f);
            Vector2 p2 = new Vector2(2f, h - 2f);
            static float EdgeDist(Vector2 a, Vector2 b, Vector2 p)
            {
                Vector2 e = b - a;
                float len = e.magnitude;
                Vector2 n = new Vector2(-e.y / len, e.x / len);
                return Vector2.Dot(p - a, n);
            }
            const float aa = 1.4f;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    var pt = new Vector2(x + 0.5f, y + 0.5f);
                    // Signed inside distance (positive inside CCW triangle p0 -> p2 -> p1)
                    float d0 = EdgeDist(p0, p2, pt);
                    float d1 = EdgeDist(p2, p1, pt);
                    float d2 = EdgeDist(p1, p0, pt);
                    float dMin = Mathf.Min(d0, Mathf.Min(d1, d2));
                    float t = Mathf.Clamp01((dMin + aa * 0.5f) / aa);
                    float a = t * t * (3f - 2f * t);
                    pixels[row + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            arrowTexture.SetPixels32(pixels);
            arrowTexture.Apply(false, true);
        }

        void OnDestroy()
        {
            if (arrowTexture) Destroy(arrowTexture);
            if (discTexture) Destroy(discTexture);
            if (radarPlateTexture) Destroy(radarPlateTexture);
            allyLabels.Clear(); capitalLabels.Clear(); carryLabels.Clear();
        }

        void TargetReadout(Game game, float scale, float w, float h)
        {
            // TargetFrame validates the original admitted actor identity/generation/world/MID/spawn
            // and latest typed flags. Selection is browser-local; Node has NOT accepted a hit/lock.
            var frame = app.TargetFrame;
            if (!TryTargetShip(game, frame, out var ship)
                || !(frame.SelectionIdentity is TargetActor actor)) return;
            var cam = app.View?.FlightCamera;
            if (!cam) return;
            var viewPos = app.View.Relative(actor.Position);
            var point = cam.WorldToScreenPoint(viewPos);
            double distance = Vector3.Distance(cam.transform.position, viewPos);
            // Original CSS hides the card at viewport <=760px. It does not hide a projected bracket.
            // Card DOM is painted after the projected canvas below.
            bool isAllyTarget = game.Ships.TryGetValue(game.You, out var meShip) && ship.Team == meShip.Team;
            Color allyHealColor = new Color(0.275f, 1f, 0.62f, 1f);
            // Browser lead is projected independently of whether the selected ship is on-screen.
            DrawTargetLead(frame, cam, scale, h, isAllyTarget ? allyHealColor : Enemy);
            if (!TargetHudGeometry.TryBracket(ship.Hull, distance, point.z,
                point.x / scale, h - point.y / scale, w, h, out double sz))
                return;
            var p = new Vector2(point.x / scale, h - point.y / scale);
            Color color = isAllyTarget ? allyHealColor : ((ship.SnapshotFlags.Value & 512) != 0 ? TargetBright : Enemy);
            Corners(p, (float)sz, color);
            if (TargetHudGeometry.TryBars(ship.HudShield, ship.HudHp, ship.ShieldMax, ship.HpMax,
                ship.HudLimitsKnown, out double shieldFill, out double hullFill))
            {
                float barWidth = (float)Math.Max(34, sz * 2);
                Fill(new Rect(p.x - barWidth / 2, p.y - (float)sz - 12, barWidth, 6), TargetBar);
                Fill(new Rect(p.x - barWidth / 2, p.y - (float)sz - 12,
                    barWidth * (float)shieldFill, 2.5f), ShieldColor);
                Fill(new Rect(p.x - barWidth / 2, p.y - (float)sz - 8.5f,
                    barWidth * (float)hullFill, 2.5f), color);
            }
            if (ship.Name == null) return; // Unknown admitted name does not become an invented label.
            int meters = TargetHudGeometry.DistanceLabel(distance);
            bool showShield = (frame.LockedId == actor.Id && game.Ships.TryGetValue(game.You, out var local)
                && (string)local.Loadout?["hull"] == "prism") || (ship.SnapshotFlags.Value & 512) != 0;
            string shieldId = ship.Loadout?["shd"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                ? (string)ship.Loadout["shd"] : null;
            if (ship != targetTextShip || ship.Name != targetTextName || targetTextMeters != meters
                || showShield != targetTextShowShield || targetLabelShield != shieldId)
            {
                targetTextShip = ship; targetTextName = ship.Name; targetTextMeters = meters;
                targetTextShowShield = showShield; targetLabelShield = shieldId;
                string suffix = showShield && TargetHudGeometry.TryShield(shieldId, out string shieldName)
                    ? " · " + shieldName.Replace(" Shield", "") : "";
                targetTextLabel = (ship.Name ?? "") + (ship.Human == true ? " ◆" : "") +
                    "  " + meters + "m" + suffix;
            }
            Baseline(p.x, p.y + (float)sz + 14, 260, targetTextLabel,
                (ship.SnapshotFlags.Value & 512) != 0 ? targetCenterBright : targetCenterEnemy);
            // Source diamond: only local P.lkTo == P.tgt. Never treat it as a server lock.
            if (frame.LockInputsKnown && frame.LockToId == actor.Id)
            {
                bool locked = frame.LockedId == actor.Id;
                float rr = (float)TargetHudGeometry.DiamondRadius(sz,
                    locked ? 1 : frame.LockProgress / TargetPolicy.LockSeconds);
                Color tint = locked ? TargetLock : new Color(1, 1, 1, .75f);
                float thickness = locked ? 2.2f : 1.4f;
                Stroke(p + new Vector2(0, -rr), p + new Vector2(rr, 0), tint, thickness);
                Stroke(p + new Vector2(rr, 0), p + new Vector2(0, rr), tint, thickness);
                Stroke(p + new Vector2(0, rr), p + new Vector2(-rr, 0), tint, thickness);
                Stroke(p + new Vector2(-rr, 0), p + new Vector2(0, -rr), tint, thickness);
                if (locked) Baseline(p.x, p.y - rr - 6, 130, isAllyTarget ? "HEAL LOCK" : "LOCKED", targetLocked);
            }
        }

        void DrawTargetLead(AdvisoryResult frame, Camera cam, float scale, float h, Color ringColor)
        {
            if (!frame.LeadPosition.HasValue) return;
            var point = cam.WorldToScreenPoint(app.View.Relative(frame.LeadPosition.Value));
            // Original leadPt marker has no 16px viewport gate; Unity clips its strokes.
            if (point.z <= 0 || float.IsNaN(point.x) || float.IsNaN(point.y)
                || float.IsInfinity(point.x) || float.IsInfinity(point.y)) return;
            var p = new Vector2(point.x / scale, h - point.y / scale);
            Ring(p, 9f, ringColor, 32, 1.8f);
            Disc(p.x, p.y, 1.8f, 1.8f, ringColor);
        }

        int CardRowHeight(string value, GUIStyle style)
        {
            if (value == null) return 0;
            // CSS #targetcard is a grid: each row expands to its wrapped text.
            return Mathf.Max(19, Mathf.CeilToInt(TextHeight(value, style, 204)) + 1);
        }

        void TargetCard(Game game, RemoteShip ship, float w)
        {
            string shield = ship.Loadout?["shd"]?.Type == Newtonsoft.Json.Linq.JTokenType.String
                ? (string)ship.Loadout["shd"] : null;
            string primary = null, secondary = null;
            if (game.Ships.TryGetValue(game.You, out var local))
            {
                primary = local.Loadout?["wep"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)local.Loadout["wep"] : null;
                secondary = local.Loadout?["wep2"]?.Type == Newtonsoft.Json.Linq.JTokenType.String ? (string)local.Loadout["wep2"] : null;
            }
            if (ship != targetCardShip || ship.Name != targetCardName || shield != targetTextShield
                || primary != targetPrimary || secondary != targetSecondary || targetHuman != ship.Human
                || targetNpc != ship.Npc)
            {
                targetCardShip = ship; targetCardName = ship.Name;
                targetTextShield = shield; targetPrimary = primary; targetSecondary = secondary;
                targetHuman = ship.Human; targetNpc = ship.Npc;
                targetTextTitle = (ship.Name ?? "") + " · " + Classification(ship.Npc, ship.Human);
                targetTextThrough = TargetHudGeometry.TryThroughPercent(primary, shield, out int a)
                    && TargetHudGeometry.TryThroughPercent(secondary, shield, out int b)
                    ? "Damage through shield: " + a + "% primary · " + b + "% secondary" : null;
            }
            bool knownShield = TargetHudGeometry.TryShield(shield, out string knownName);
            int titleHeight = CardRowHeight(targetTextTitle, cardTitle);
            int shieldHeight = CardRowHeight(knownShield ? knownName : null, cardLine);
            int throughHeight = CardRowHeight(targetTextThrough, cardSmall);
            var card = HudCollisionLayout.LogicalTargetCard(w, titleHeight, shieldHeight, throughHeight);
            float x = (float)card.X, height = (float)card.Height;
            Fill(new Rect(x, 124, 230, height), TargetPanel);
            Fill(new Rect(x, 124, 2, height), Enemy);
            float y = 134;
            Label(new Rect(x + 14, y, 204, titleHeight), targetTextTitle, cardTitle);
            y += titleHeight;
            if (knownShield)
            {
                Label(new Rect(x + 14, y, 204, shieldHeight), knownName, cardLine);
                y += shieldHeight;
            }
            if (targetTextThrough != null)
                Label(new Rect(x + 14, y, 204, throughHeight), targetTextThrough, cardSmall);
        }

        static string Classification(string npc, bool? human) =>
            TargetHudGeometry.TryClassification(npc, human, out string label) ? label : "AI";

        static void Edges(Rect rect, Color edge)
        {
            Fill(new Rect(rect.x, rect.y, rect.width, 1), edge);
            Fill(new Rect(rect.x, rect.yMax - 1, rect.width, 1), edge);
            Fill(new Rect(rect.x, rect.y, 1, rect.height), edge);
            Fill(new Rect(rect.xMax - 1, rect.y, 1, rect.height), edge);
        }

        // .ab.wide: min 120, max 180, padding 8/12, gap 4.
        float WideWidth(string name, string sub) => Mathf.Clamp(Mathf.Ceil(
            Mathf.Max(TextWidth(name, wideName), TextWidth(sub, wideSub))) + 26, 120, 180);

        float WideHeight(string name, string sub, float width) =>
            18 + TextHeight(name, wideName, width - 26) + 4 + TextHeight(sub, wideSub, width - 26);

        void WideCard(Rect rect, string name, string sub)
        {
            Box(rect);
            float nameHeight = TextHeight(name, wideName, rect.width - 26);
            Label(new Rect(rect.x + 13, rect.y + 9, rect.width - 26, nameHeight), name, wideName);
            Label(new Rect(rect.x + 13, rect.y + 13 + nameHeight, rect.width - 26,
                TextHeight(sub, wideSub, rect.width - 26)), sub, wideSub);
        }

        string ShieldResist(Newtonsoft.Json.Linq.JToken loadout)
        {
            var id = loadout?["shd"];
            if (id?.Type != Newtonsoft.Json.Linq.JTokenType.String) return "";
            var res = StationUI.Catalog?["SHIELDS"]?[(string)id]?["res"];
            if (res?["l"] == null || res["k"] == null || res["x"] == null) return "";
            return "L " + Mathf.RoundToInt((float)res["l"] * 100) + "% · K "
                + Mathf.RoundToInt((float)res["k"] * 100) + "% · E "
                + Mathf.RoundToInt((float)res["x"] * 100) + "%";
        }

        static string SkillCaption(SkillPresentation.Card card) =>
            card == null ? "UNKNOWN" : card.State == "UNKNOWN" || card.State == "DESTROYED"
                ? card.State : card.Skill.Name;

        // .ab.sk: 92 wide, min 54, padding 8, centred content. Binding in <b>, skill name in <span>.
        float SkillHeightOf(SkillPresentation.Card card) =>
            Mathf.Max(54, 18 + 19.5f + 4 + TextHeight(SkillCaption(card), skillName, 74));

        void SkillCard(Rect rect, SkillPresentation.Card card, string binding, bool danger = false)
        {
            Box(rect);
            if (danger)
            {
                // #ask0.danger flareflash .55 s steps(2): red fill + border, then dark red.
                bool flash = (Time.realtimeSinceStartupAsDouble % .55) < .275;
                Fill(rect, NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
                    ? (flash ? Hex("#aa0022") : Hex("#330011"))
                    : Color.Lerp(NativeUiTheme.Backdrop, NativeUiTheme.Danger, flash ? .65f : .22f));
                Edges(rect, Enemy);
            }
            if (card != null && card.State == "ACTIVE") Edges(rect, Accent);
            if (card != null && card.Fill.HasValue && card.Remaining > 0)
            {
                // .cd grows upwards by remaining / total.
                float cover = (float)((rect.height - 2) * card.Fill.Value);
                Fill(new Rect(rect.x + 1, rect.yMax - 1 - cover, rect.width - 2, cover),
                    NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .55f));
            }
            string caption = SkillCaption(card);
            string seconds = card?.Countdown ?? "";
            float nameHeight = TextHeight(caption, skillName, rect.width - 18);
            float top = rect.y + (rect.height - 23.5f - nameHeight) / 2;
            skillKey.normal.textColor = card != null && card.State == "COOLDOWN" ? Muted : Ally;
            Label(new Rect(rect.x + 9, top, rect.width - 18, 19.5f),
                seconds.Length == 0 ? binding : binding + " · " + seconds, skillKey);
            Label(new Rect(rect.x + 9, top + 23.5f, rect.width - 18, nameHeight), caption, skillName);
        }

        // Profile is a detached deep clone. Rebuild the material list and skill line
        // on accepted inventory updates, not every repaint while holding the scoop.
        int cargoRevision = -1;
        string cargoMaterial, cargoSkills;

        // .cargo: min 300 wide, padding 8/16, 14px title, 6px bar (margin 6), two 12px dim lines.
        void Cargo(Game game, HudReadout r, float cx)
        {
            if (cargoRevision != game.Station.Revision)
            {
                cargoRevision = game.Station.Revision;
                cargoMaterial = game.TryMiningCargoText(out var accepted) ? accepted : null;
                cargoSkills = SkillLine(game);
            }
            string held = cargoMaterial ?? r.CargoState;
            if (held == "Hold empty" && game.FishingRigFitted) held = "Hold empty · fishing rig fitted";
            else if (held == "Hold empty" && game.FuelScoopFitted) held = "Hold empty · fuel scoop fitted";
            string skills = cargoSkills;
            string goal = null;
            try { goal = app.Services?.PinnedGoalText(game.Docked, game.Station.Profile); }
            catch (Exception) { goal = null; }
            if (string.IsNullOrEmpty(goal)) goal = null;
            float width = Mathf.Max(300, Mathf.Ceil(Mathf.Max(
                Mathf.Max(TextWidth(r.Cargo, cargoText), TextWidth(held, cargoSub)),
                Mathf.Max(TextWidth(skills, cargoSub), TextWidth(goal, cargoGoal)))) + 34);
            float height = 75 + (skills != null ? 18 : 0) + (goal != null ? 18 : 0);
            var box = new Rect(cx - width / 2, (float)HudLayoutIntent.CargoTop, width, height);
            Fill(box, NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .75f));
            Edges(box, Line);
            Label(new Rect(box.x + 17, box.y + 9, width - 34, 21), r.Cargo, cargoText);
            Fill(new Rect(box.x + 17, box.y + 36, width - 34, 6), NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .18f));
            Fill(new Rect(box.x + 17, box.y + 36, (width - 34) * (float)r.CargoFill, 6), Ally);
            float y = box.y + 48;
            Label(new Rect(box.x + 17, y, width - 34, 18), held, cargoSub);
            if (skills != null) { y += 18; Label(new Rect(box.x + 17, y, width - 34, 18), skills, cargoSub); }
            if (goal != null) { y += 18; Label(new Rect(box.x + 17, y, width - 34, 18), goal, cargoGoal); }
        }

        static string SkillLine(Game game)
        {
            var xp = game.Station.Profile?["skills"] as Newtonsoft.Json.Linq.JObject;
            var table = StationUI.Catalog?["XP_AT"] as Newtonsoft.Json.Linq.JArray;
            if (xp == null || table == null) return null;
            bool fishing = game.FishingRigFitted;
            bool scooping = game.FuelScoopFitted;
            double Xp(string key)
            {
                var token = xp[key];
                return token != null && (token.Type == Newtonsoft.Json.Linq.JTokenType.Integer
                    || token.Type == Newtonsoft.Json.Linq.JTokenType.Float) ? Math.Max(0, (double)token) : 0;
            }
            int Level(double value) => Qub3.Native.FishingPolicy.FishingCatalog.LevelOf(value);
            double mine = Xp(fishing ? "fishing" : scooping ? "skimming" : "mining");
            int level = Level(mine);
            string progress = "";
            if (level < 60 && level + 1 < table.Count)
            {
                double from = (double)table[level], to = (double)table[level + 1];
                if (to > from) progress = " · " + (int)Math.Floor((mine - from) / (to - from) * 100) + "% to " + (level + 1);
            }
            return (fishing ? "Fishing " : scooping ? "Skimming " : "Mining ") + level + progress
                + " · Salvage " + Level(Xp("salvage")) + " · Hauling " + Level(Xp("hauling"));
        }

        public const string ShowFpsKey = "qub3.native.visuals.showFps";
        public static bool ShowFps
        {
            get => PlayerPrefs.GetInt(ShowFpsKey, 0) != 0;
            set { PlayerPrefs.SetInt(ShowFpsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }
        int fpsFrames; float fpsTime, fpsWorst; string fpsText = "";

        void DrawFps()
        {
            if (Event.current.type != EventType.Repaint || app == null || !ShowFps || app.SettingsOpen)
                return;
            float scale = HudScale;
            if (scale <= 0) return;
            Styles();
            float dtf = Time.unscaledDeltaTime * 1000f;
            fpsFrames++; fpsTime += dtf; fpsWorst = Mathf.Max(fpsWorst, dtf);
            if (fpsTime >= 500f)
            {
                fpsText = Mathf.RoundToInt(fpsFrames * 1000f / fpsTime) + " fps · " + (fpsTime / fpsFrames).ToString("F1")
                    + " ms avg · " + fpsWorst.ToString("F1") + " ms worst";
                fpsFrames = 0; fpsTime = 0; fpsWorst = 0;
            }
            int oldDepth = GUI.depth;
            Matrix4x4 old = GUI.matrix;
            GUI.depth = -150;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * old;
            Label(new Rect(16, 36, 420, 20), fpsText, dim);
            GUI.matrix = old;
            GUI.depth = oldDepth;
        }

        static readonly (string Label, int Page)[] DockQuickBarItems =
        {
            ("[1] Deck", 0),
            ("[2] Workshop", 2),
            ("[3] Hangar", 1),
            ("[4] Vault", 3),
            ("[5] Exchange", 4),
            ("[6] Skills", 5),
            ("[J] Bio-Lab", -4),
            ("[V] PvP", -3),
            ("[G] Pilot", -5),
            ("[M] Map", -2),
        };

        void DrawDockedQuickBar()
        {
            if (app == null || !app.DockedQuickBarVisible)
                return;
            var game = app.CurrentGame;
            if (game == null || !game.Docked)
                return;

            float scale = Mathf.Clamp(NativeUiTheme.UiScale, 0.75f, 1.5f);
            float virtualW = Screen.width / scale;
            float virtualH = Screen.height / scale;

            int oldDepth = GUI.depth;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.depth = -30;
            if (Mathf.Abs(scale - 1f) > 0.001f)
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * oldMatrix;

            try
            {
                float padX = 8f;
                float padY = 6f;
                float gap = 5f;
                float btnH = 28f;
                int count = DockQuickBarItems.Length;
                float maxBarW = Mathf.Max(340f, virtualW - 24f);
                float idealBtnW = 90f;
                float totalIdealW = padX * 2f + count * idealBtnW + (count - 1) * gap;
                float barW = Mathf.Min(totalIdealW, maxBarW);
                float btnW = (barW - padX * 2f - (count - 1) * gap) / count;
                float barH = btnH + padY * 2f;
                Rect barRect = new Rect((virtualW - barW) * 0.5f, virtualH - barH - 10f, barW, barH);

                GUI.Box(barRect, GUIContent.none, NativeMenuSkin.RoundedPanel);
                // Subtle top accent sheen along the dock bar
                NativeMenuSkin.Fill(
                    new Rect(barRect.x + 12f, barRect.y + 1f, Mathf.Max(0f, barRect.width - 24f), 2f),
                    NativeUiTheme.WithAlpha(NativeUiTheme.Accent, 0.75f));

                var station = app.Services;
                bool stationOpen = station != null && station.Open;
                int stationTab = stationOpen ? station.CurrentTab : -1;
                bool pvpOpen = app.RankedPvpOpen;
                bool bioOpen = app.BioLabOpen;
                bool pilotOpen = app.PilotCommandOpen;
                bool mapOpen = app.StarMapOpen;
                bool stationSupported = game.Station.Supported;

                // Count ready Hydroponics crops for live Bio-Lab badge (matches mmo/bio.js plots schema)
                int readyPlots = NativeMmoPanel.CountReadyBioPlots(game);

                var idleStyle = NativeMenuSkin.PillButton;
                var activeStyle = NativeMenuSkin.PillActive;
                float bx = barRect.x + padX;
                float by = barRect.y + padY;

                for (int i = 0; i < count; i++)
                {
                    var item = DockQuickBarItems[i];
                    bool isActive = item.Page >= 0
                        ? (stationOpen && stationTab == item.Page)
                        : item.Page == -4 ? bioOpen
                        : item.Page == -3 ? pvpOpen
                        : item.Page == -5 ? pilotOpen
                        : mapOpen;
                    bool enabled = item.Page < 0 || stationSupported;
                    string label = item.Label;
                    if (item.Page == -4 && readyPlots > 0)
                        label = "[J] Bio (" + readyPlots + ")";
                    else if (item.Page == -3 && game.Matches.Queued)
                        label = "[V] PvP ●";

                    bool prevEnabled = GUI.enabled;
                    GUI.enabled = enabled;
                    if (GUI.Button(new Rect(bx, by, btnW, btnH), label, isActive ? activeStyle : idleStyle))
                    {
                        if (item.Page >= 0)
                            app.OpenDockedStationPage(item.Page);
                        else if (item.Page == -4)
                            app.ToggleBioLabFromDock();
                        else if (item.Page == -3)
                            app.ToggleRankedPvpFromDock();
                        else if (item.Page == -5)
                            app.TogglePilotFromDock();
                        else
                            app.ToggleStarMapFromDock();
                    }
                    GUI.enabled = prevEnabled;
                    bx += btnW + gap;
                }
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.depth = oldDepth;
            }
        }

        // Interactive top-center HUD overlays for queue status and incoming duels.
        // Runs on ALL IMGUI events so buttons remain clickable both in flight and while docked.
        void DrawLivePvpAndBioOverlays()
        {
            if (app == null) return;
            var game = app.CurrentGame;
            if (game == null || !game.Welcomed || !game.Playing || game.Fatal) return;

            bool queued = game.Matches.Queued && !game.Matches.InMatch;
            var challenge = game.Matches.Challenge;
            bool incomingDuel = challenge != null && challenge.Incoming && !game.Matches.InMatch;
            if (!queued && !incomingDuel) return;

            float scale = Mathf.Clamp(NativeUiTheme.UiScale, 0.75f, 1.5f);
            float vw = Screen.width / scale;
            int oldDepth = GUI.depth;
            Matrix4x4 oldMatrix = GUI.matrix;
            GUI.depth = -45;
            if (Mathf.Abs(scale - 1f) > 0.001f)
                GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f)) * oldMatrix;

            try
            {
                Styles();
                float topY = 12f;

                if (queued)
                {
                    string qMode = (game.Matches.QueueMode ?? "PVP").ToUpperInvariant();
                    string qLabel = qMode == "SOLO" ? "RANKED 1V1 QUEUE" : "RANKED 5V5 QUEUE (" + qMode + ")";
                    if (game.Matches.QueueCount > 0)
                        qLabel += " · " + game.Matches.QueueCount + " searching";
                    if (game.Matches.QueueSeconds.HasValue && game.Matches.QueueSeconds.Value > 0)
                        qLabel += " · " + game.Matches.QueueSeconds.Value + "s";

                    float pillW = Mathf.Min(vw - 24f, 440f);
                    float pillH = 34f;
                    Rect pill = new Rect((vw - pillW) * 0.5f, topY, pillW, pillH);
                    GUI.Box(pill, GUIContent.none, NativeMenuSkin.RoundedPanel);
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f);
                    NativeMenuSkin.Fill(new Rect(pill.x + 10f, pill.y + 12f, 10f, 10f),
                        NativeUiTheme.WithAlpha(NativeUiTheme.Gold, pulse));
                    NativeMenuSkin.Fill(new Rect(pill.x + 12f, pill.y + 1f, pill.width - 24f, 2f),
                        NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.85f));
                    GUI.Label(new Rect(pill.x + 28f, pill.y + 6f, pill.width - 118f, 22f),
                        "<b>" + qLabel + "</b>", NativeMenuSkin.Note);
                    if (GUI.Button(new Rect(pill.xMax - 84f, pill.y + 5f, 76f, 24f), "✕ Cancel", NativeMenuSkin.PillButton))
                    {
                        if (!game.MatchControl("cancel"))
                            game.Session.Send(new Newtonsoft.Json.Linq.JObject { ["t"] = "cancel" });
                    }
                    topY += pillH + 8f;
                }

                if (incomingDuel)
                {
                    float toastW = Mathf.Min(vw - 24f, 470f);
                    float toastH = 36f;
                    Rect toast = new Rect((vw - toastW) * 0.5f, topY, toastW, toastH);
                    GUI.Box(toast, GUIContent.none, NativeMenuSkin.RoundedPanel);
                    NativeMenuSkin.Fill(new Rect(toast.x + 12f, toast.y + 1f, toast.width - 24f, 2f),
                        new Color(0.95f, 0.35f, 0.38f, 0.92f));
                    string challenger = string.IsNullOrEmpty(challenge.From) ? "A pilot" : challenge.From;
                    GUI.Label(new Rect(toast.x + 14f, toast.y + 7f, toast.width - 178f, 22f),
                        "<b>⚔ HUB DUEL:</b> " + challenger + " challenges you!", NativeMenuSkin.Note);
                    if (GUI.Button(new Rect(toast.xMax - 158f, toast.y + 6f, 74f, 24f), "Accept", NativeMenuSkin.PillActive))
                        game.MatchControl("duelaccept");
                    if (GUI.Button(new Rect(toast.xMax - 80f, toast.y + 6f, 72f, 24f), "Decline", NativeMenuSkin.PillButton))
                        game.MatchControl("duelcancel");
                }
            }
            finally
            {
                GUI.matrix = oldMatrix;
                GUI.depth = oldDepth;
            }
        }

        static readonly (string Key, string Short, string Id, Color Tint)[] TacticalCellSlots =
        {
            ("7", "HULL", "cons_hull_patch", new Color(0.32f, 0.92f, 0.56f, 1f)),
            ("8", "SHLD", "cons_shield_cell", new Color(0.35f, 0.78f, 1f, 1f)),
            ("9", "VENT", "cons_thermal_purge", new Color(1f, 0.76f, 0.30f, 1f)),
            ("0", "SURGE", "cons_overdrive_cell", new Color(1f, 0.38f, 0.52f, 1f)),
        };

        string scoopTitle, scoopDetail, scoopGas, scoopTool, scoopYield, scoopHold;
        int scoopRevision;
        bool scoopMouse, scoopRetry;

        void DrawScoopPrompt(Game game, float w, float h, bool cockpit)
        {
            if (!game.ScoopFlight || game.FishingRigFitted) return;
            bool inside = game.IsInsideGasCloud(out string gasName);
            double now = Time.realtimeSinceStartupAsDouble;
            string tool = game.FittedFuelScoopId;
            // A quick crossing into a different cloud must switch the prompt immediately.
            bool retry = inside && tool != null && now < game.BioNoticeUntil
                && game.BioNotice?.StartsWith("No yield", StringComparison.Ordinal) == true
                && game.BioNotice.IndexOf(gasName, StringComparison.Ordinal) >= 0;
            string result = tool != null && !retry && (!inside || game.LastSkimmedGas == gasName)
                && now - game.LastSkimmedAt < 2.6
                ? game.LastSkimmedText : null;
            if (!inside && result == null) return;
            bool mouse = app.CockpitToolMode() == 3;
            if (scoopTitle == null || scoopGas != gasName || scoopTool != tool || scoopMouse != mouse
                || scoopRetry != retry || scoopRevision != game.Station.Revision
                || scoopYield != result || scoopHold != game.ScoopHoldText)
            {
                scoopGas = gasName; scoopTool = tool; scoopMouse = mouse; scoopRetry = retry;
                scoopRevision = game.Station.Revision;
                scoopYield = result; scoopHold = game.ScoopHoldText;
                if (tool == null)
                {
                    scoopTitle = gasName + " · Fit a Fuel Scoop";
                    scoopDetail = "Hub Workshop · Tools";
                }
                else
                {
                    scoopTitle = result ?? (gasName + (game.ScoopHoldFull ? ""
                        : retry ? " · No yield · Keep holding"
                        : mouse ? " · Hold [K], LMB or RMB" : " · Hold [K] to skim"));
                    string detail = game.LastSkimmedSeed;
                    if (result == null)
                    {
                        int tier = game.FittedFuelScoopTier;
                        string roman = tier == 5 ? "V" : tier == 4 ? "IV" : tier == 3 ? "III" : tier == 2 ? "II" : "I";
                        string rarity = game.FittedFuelScoopRarity;
                        detail = "Scoop Mk " + roman + (string.IsNullOrEmpty(rarity)
                            || string.Equals(rarity, "common", StringComparison.OrdinalIgnoreCase) ? "" : " · " + rarity.ToUpperInvariant());
                    }
                    scoopDetail = detail == null ? scoopHold : scoopHold == null ? detail : detail + " · " + scoopHold;
                }
            }
            float width = Mathf.Min(w - 32, Mathf.Max(300, 28 + Mathf.Max(
                TextWidth(scoopTitle, center), TextWidth(scoopDetail, cargoSub))));
            float height = string.IsNullOrEmpty(scoopDetail) ? 28 : 46;
            // NativeXpToast occupies the band 164–199 units from the bottom.
            // Keep the right-hand tactical cells clear even at compact HUD widths.
            float x = Mathf.Max(16, Mathf.Min((w - width) * .5f, w - 320 - width));
            var box = new Rect(x, h - (cockpit ? 28 : 208) - height, width, height);
            Color accent = tool == null || game.ScoopHoldFull ? BoostColor : Ally;
            Fill(box, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .94f));
            Edges(box, NativeUiTheme.WithAlpha(accent, .8f));
            Label(new Rect(x + 8, box.y + 5, width - 16, 18), scoopTitle, center);
            if (!string.IsNullOrEmpty(scoopDetail))
            {
                var prev = cargoSub.normal.textColor;
                cargoSub.normal.textColor = accent;
                Label(new Rect(x + 8, box.y + 23, width - 16, 18), scoopDetail, cargoSub);
                cargoSub.normal.textColor = prev;
            }
        }

        void DrawFlightBioHud(Game game, float w, float h, bool cockpit, bool safe)
        {
            if (game == null || game.Docked || !game.Playing || game.Sector == "tut") return;

            DrawScoopPrompt(game, w, h, cockpit);

            // 2. Active Ration Buff Pill + 4-Slot Tactical Consumables Bar ([7]-[0])
            var bio = game.BioState;
            var activeBuff = bio?["buff"] as JObject;
            var cds = bio?["cds"] as JObject;
            var stock = bio?["stock"] as JObject;
            double elapsed = game.BioStateReceivedAt > 0
                ? Math.Max(0.0, Time.realtimeSinceStartupAsDouble - game.BioStateReceivedAt)
                : 0.0;

            int totalCells = 0;
            for (int i = 0; i < TacticalCellSlots.Length; i++)
            {
                string id = TacticalCellSlots[i].Id;
                int cnt = stock?[id] != null ? (int)stock[id] : 0;
                totalCells += cnt;
            }

            int buffRemSec = activeBuff?["remSec"] != null
                ? Math.Max(0, (int)Math.Ceiling((double)activeBuff["remSec"] - elapsed))
                : 0;
            bool hasBuff = activeBuff != null && buffRemSec > 0;
            bool showCells = (!safe || totalCells > 0) && !CompetitiveMatchState.Arena(game.Sector);
            if (!hasBuff && !showCells) return;

            float right = w - 20f;
            float baseY = cockpit ? h - 88f : h - 222f;

            if (showCells)
            {
                float slotW = 68f;
                float slotH = 38f;
                float gap = 6f;
                float stripW = TacticalCellSlots.Length * slotW + (TacticalCellSlots.Length - 1) * gap;
                float sx = right - stripW;
                for (int i = 0; i < TacticalCellSlots.Length; i++)
                {
                    var slot = TacticalCellSlots[i];
                    int qty = stock?[slot.Id] != null ? (int)stock[slot.Id] : 0;
                    double rawCd = cds?[slot.Id] != null ? (double)cds[slot.Id] : 0.0;
                    int cdSec = Math.Max(0, (int)Math.Ceiling(rawCd - elapsed));
                    Rect r = new Rect(sx + i * (slotW + gap), baseY, slotW, slotH);
                    Fill(r, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, qty > 0 ? 0.86f : 0.45f));
                    Color borderCol = cdSec > 0
                        ? new Color(1f, 0.48f, 0.32f, 0.85f)
                        : qty > 0 ? NativeUiTheme.WithAlpha(slot.Tint, 0.85f) : NativeUiTheme.WithAlpha(NativeUiTheme.Border, 0.55f);
                    Edges(r, borderCol);
                    Fill(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, 2f),
                        NativeUiTheme.WithAlpha(slot.Tint, qty > 0 && cdSec == 0 ? 0.90f : 0.25f));
                    var prev = dim.normal.textColor;
                    dim.normal.textColor = qty > 0 ? NativeUiTheme.Ink : NativeUiTheme.InkDim;
                    Label(new Rect(r.x + 5f, r.y + 5f, r.width - 10f, 14f), "[" + slot.Key + "] " + slot.Short, dim);
                    dim.normal.textColor = cdSec > 0 ? new Color(1f, 0.55f, 0.45f, 1f) : (qty > 0 ? slot.Tint : NativeUiTheme.InkDim);
                    Label(new Rect(r.x + 5f, r.y + 20f, r.width - 10f, 14f), cdSec > 0 ? (cdSec + "s CD") : ("×" + qty), dim);
                    dim.normal.textColor = prev;
                }
                baseY -= 28f;
            }

            if (hasBuff)
            {
                string bName = (string)activeBuff["name"] ?? "Ration Buff";
                string timeTxt = (buffRemSec / 60) + ":" + (buffRemSec % 60).ToString("D2");
                float bw = 248f;
                Rect br = new Rect(right - bw, baseY, bw, 22f);
                Fill(br, new Color(0.06f, 0.17f, 0.14f, 0.88f));
                Edges(br, new Color(0.32f, 0.92f, 0.62f, 0.85f));
                var prev = dim.normal.textColor;
                dim.normal.textColor = new Color(0.62f, 0.98f, 0.78f, 1f);
                Label(new Rect(br.x + 8f, br.y + 3f, br.width - 16f, 16f), "✦ " + bName + "  ·  " + timeTxt, dim);
                dim.normal.textColor = prev;
            }
        }

        void OnGUI()
        {
            DrawFps();
            DrawDockedQuickBar();
            DrawLivePvpAndBioOverlays();
            if (Event.current.type != EventType.Repaint || app == null || app.IsOverlayOpen)
                return;
            Game game = app.CurrentGame;
            HudReadout r = cachedGame == game ? cached : null;
            if (r == null)
                return;
            Styles();
            // Fixed CSS pixels anchored to the window edges, like the browser HUD.
            float scale = HudScale;
            if (scale <= 0)
                return;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * old;
            float w = Screen.width / scale,
                h = Screen.height / scale,
                cx = w * .5f;
            // Browser cockpit CSS hides .status/.abil/.cargo; lead owns physical cockpit instruments.
            bool cockpit = app.View != null && app.View.Cockpit;
            DrawArenaScore(game, cx);
            float radarRadius = Mathf.Min(78, w * .09f);
            bool safe = r.Hub || SectorNotices.IsSafe(game.Sector);
            float radarY = h - radarRadius * .62f - 22;
            if (w < 740)
            {
                radarY -= Mathf.Min(w <= 600 && safe ? 340 : 180, h * .55f);
                if (radarY - radarRadius * .6f - 28 < h / 2 + 8)
                    radarY = Mathf.Min(radarY, h / 2 - radarRadius * .6f - 12);
            }
            Radar(game, cx, cockpit ? h * .62f : radarY, w);
            Vector2 aim = ReticleScreen(app, game) / scale;
            Reticle(aim.x, aim.y);
            DrawProjectedShips(game, scale, w, h);
            TargetReadout(game, scale, w, h);
            DrawProjectedGates(game, scale, w, h);
            DrawDockGuidance(game, scale, w, h); // NativeHUD.DockMarker.cs
            DrawArenaMarkers(game, scale, w, h);
            DrawArenaTurrets(game, scale, w, h);
            // Browser #targetcard is DOM above the projected canvas. Keep its
            // reservation and drawing at the same measured row bounds.
            if (Screen.width > 760 && game.Sector != "tut" && TryTargetShip(game, app.TargetFrame, out var cardShip)
                && cardShip.Name != null)
                TargetCard(game, cardShip, w);
            // Browser projected canvas is below DOM cargo/status/ability panels. Paint the
            // translucent panels AFTER the source-coordinate arrows and markers so
            // their text/bindings win; never shift or drop an in-world indicator.
            if (!cockpit && SectorNotices.HudTag(game.Sector) != null)
                Cargo(game, r, cx);
            if (!cockpit)
            {
                // .status: left/bottom 20, width min(300, 42vw), padding 12/14, gap 6.
                float panel = Mathf.Min(300, w * .42f), x = 20, y = h - 20 - 136.5f,
                    inner = panel - 30;
                Box(new Rect(x, y, panel, 136.5f));
                Gauge(x + 15, y + 13, inner, "Shield", r.Shield, r.ShieldFill, ShieldColor);
                Gauge(x + 15, y + 38.5f, inner, "Hull", r.Hull, r.HullFill, r.LowHull ? Enemy : Ink);
                Gauge(x + 15, y + 64, inner, "Boost", r.Boost, r.BoostFill, BoostColor);
                float speedTop = y + 93.5f, sx = x + 15;
                float speedWidth = TextWidth(r.Speed, big);
                Label(new Rect(sx, speedTop, speedWidth, 30), r.Speed, big);
                sx += speedWidth + 10;
                float unitWidth = TextWidth("m/s", unit);
                Label(new Rect(sx, speedTop + 12, unitWidth, 19), "m/s", unit);
                Label(new Rect(sx + unitWidth + 10, speedTop + 12, 140, 19), r.Throttle, unit);

                if (r.Gravity != null && game.World.GravityEnabled)
                {
                    var gravityArea = new Rect(x, y - 27, panel, 24);
                    Box(gravityArea);
                    Fill(new Rect(x, gravityArea.y, 3, gravityArea.height), SectorGateVisual.GravityBeacon);
                    string control = app.InputCardHint("engine")
                        + (game.Predictor.State.EngineOff ? " restart" : " coast");
                    float readoutWidth = TextWidth(r.Gravity, text);
                    float keyWidth = TextWidth(control, unit);
                    if (readoutWidth + keyWidth + 30 <= panel)
                    {
                        Label(new Rect(x + 12, gravityArea.y, readoutWidth, 24), r.Gravity, text);
                        Label(new Rect(x + panel - keyWidth - 12, gravityArea.y, keyWidth, 24), control, unit);
                    }
                    else Label(gravityArea, r.Gravity, hintText);
                    if (r.CarrierApproach != null)
                    {
                        var approachArea = new Rect(x, y - 54, panel, 24);
                        Box(approachArea);
                        Label(new Rect(x + 12, approachArea.y, panel - 24, 24), r.CarrierApproach, hintText);
                    }
                }
                // .abil: right/bottom 20, weapon row under the skill row, 8px gaps.
                float right = w - 20, skillBottom = h - 20;
                if (!safe)
                {
                    game.Ships.TryGetValue(game.You, out var localShip);
                    string primary = WeaponReadout.CatalogName(
                        localShip?.Loadout, "wep", StationUI.Catalog, "WEAPONS", game.Station.Supported);
                    string secondary = WeaponReadout.CatalogName(
                        localShip?.Loadout, "wep2", StationUI.Catalog, "WEAPONS", game.Station.Supported);
                    string shield = WeaponReadout.CatalogName(
                        localShip?.Loadout, "shd", StationUI.Catalog, "SHIELDS", game.Station.Supported);
                    if (game.Weapons.Known)
                    {
                        if (game.Weapons.PrimaryHot) primary += " · hot";
                        if (game.Weapons.SecondaryHot) secondary += " · hot";
                    }
                    secondary = app.InputCardHint("fire2") + " " + secondary;
                    string resist = ShieldResist(localShip?.Loadout);
                    float firstWidth = WideWidth(primary, secondary), secondWidth = WideWidth(shield, resist);
                    float wideHeight = Mathf.Max(WideHeight(primary, secondary, firstWidth),
                        WideHeight(shield, resist, secondWidth));
                    float top = h - 20 - wideHeight;
                    WideCard(new Rect(right - secondWidth - 8 - firstWidth, top, firstWidth, wideHeight),
                        primary, secondary);
                    WideCard(new Rect(right - secondWidth, top, secondWidth, wideHeight), shield, resist);
                    skillBottom = top - 8;
                }
                float skillHeight = Mathf.Max(SkillHeightOf(game.Skills.Get(0)),
                    Mathf.Max(SkillHeightOf(game.Skills.Get(1)), SkillHeightOf(game.Skills.Get(2))));
                float skillY = skillBottom - skillHeight;
                SkillCard(new Rect(right - 292, skillY, 92, skillHeight), game.Skills.Get(0), game.SkillRequestsSupported ? app.InputCardHint("flare") : "READ ONLY",
                    game.LocalAlive && game.Threat.LockCount > 0 && game.Skills.Get(0)?.State == "READY");
                SkillCard(new Rect(right - 192, skillY, 92, skillHeight), game.Skills.Get(1), game.SkillRequestsSupported ? app.InputCardHint("repair") : "READ ONLY");
                SkillCard(new Rect(right - 92, skillY, 92, skillHeight), game.Skills.Get(2), game.SkillRequestsSupported ? app.InputCardHint("skill") : "READ ONLY");
            }

            // Original sector target text is at rx, ry + 46: center + 18px.
            // Unknown XP, fish state or query never becomes a guessed ore readout.
            string mining = null, miningColor = null;
            bool miningKnown = !r.Hub && app.TryMiningReadout(out mining, out miningColor);
            if (miningKnown && mining != null)
            {
                miningText.normal.textColor = RuntimeColor(miningColor ?? "#f3ecff");
                Baseline(aim.x, aim.y + 46, 380, mining, miningText);
            }
            if (game.LocalAlive)
            {
                // 80% QUB3 / Star Citizen virtual-joystick cursor + 20% War Thunder aim-circle & chase-ring blend.
                FlightHudGeometry.Cursor(
                    w,
                    h,
                    app.FlightCursorX,
                    app.FlightCursorY,
                    out double px,
                    out double py,
                    out double radius
                );
                Vector2 center = new Vector2(cx, h * .5f);
                Vector2 curPos = new Vector2((float)px, (float)py);
                if (!wtChaseReady)
                {
                    wtChasePos = curPos;
                    wtChaseReady = true;
                }
                else
                {
                    float chaseT = 1f - Mathf.Exp(-10f * Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f));
                    wtChasePos = Vector2.Lerp(wtChasePos, curPos, chaseT);
                }

                // Outer virtual-joystick boundary ring + subtle center deadzone lock ring
                Ring(center, (float)radius, NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .22f), 96, 1.25f);
                float dzR = Mathf.Max(5.5f, (float)radius * 0.055f);
                Ring(center, dzR, NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .24f), 28, 1.1f);

                // Smoothly lagging War Thunder nose-chase ring (shows pull-into-turn inertia)
                Vector2 toCur = curPos - center;
                float dist = toCur.magnitude;
                if (dist > dzR * 0.9f)
                {
                    Vector2 dir = toCur / dist;
                    // Subtle tether from deadzone edge to aim circle edge
                    float aimRingR = 11.5f;
                    if (dist > dzR + aimRingR + 2f)
                    {
                        var cursorLine = Accent;
                        cursorLine.a = .24f;
                        Stroke(center + dir * dzR, curPos - dir * aimRingR, cursorLine, 1.35f);

                        // Small War Thunder directional chevron mid-tether
                        Vector2 mid = Vector2.Lerp(center + dir * dzR, curPos - dir * aimRingR, 0.62f);
                        Vector2 perp = new Vector2(-dir.y, dir.x);
                        var chevCol = NativeUiTheme.WithAlpha(Accent, .42f);
                        Stroke(mid - dir * 4.5f + perp * 3.5f, mid, chevCol, 1.35f);
                        Stroke(mid - dir * 4.5f - perp * 3.5f, mid, chevCol, 1.35f);
                    }

                    // Lagging chase ring (subtle translucent follower between bore & aim circle)
                    if ((wtChasePos - curPos).magnitude > 2.5f)
                        Ring(wtChasePos, 7.5f, NativeUiTheme.WithAlpha(NativeUiTheme.Ink, .30f), 24, 1.15f);
                }

                // War Thunder Aim Circle at cursor position with 4 crisp inward cardinal ticks + center pip
                float wtR = dist > dzR ? 11.5f : 9.5f;
                Color aimCol = NativeUiTheme.WithAlpha(Accent, dist > dzR ? .92f : .62f);
                Ring(curPos, wtR, aimCol, 36, 1.6f);
                float tickOut = wtR + 1.5f, tickIn = wtR - 3.2f;
                Stroke(curPos + new Vector2(0, -tickOut), curPos + new Vector2(0, -tickIn), aimCol, 1.35f);
                Stroke(curPos + new Vector2(0, tickOut), curPos + new Vector2(0, tickIn), aimCol, 1.35f);
                Stroke(curPos + new Vector2(-tickOut, 0), curPos + new Vector2(-tickIn, 0), aimCol, 1.35f);
                Stroke(curPos + new Vector2(tickOut, 0), curPos + new Vector2(tickIn, 0), aimCol, 1.35f);
                Disc(curPos.x, curPos.y, 1.6f, 1.6f, aimCol);
            }
            else
            {
                wtChaseReady = false;
            }
            // Browser engineHUD: empty in ordinary Hub flight, but docking
            // guidance and engines-off remain visible. Do not draw a persistent
            // gear banner through the normal chase ship.
            var warning = HudCollisionLayout.EngineWarning(w, h, cockpit, app.IsOverlayOpen,
                r.Hub && game.Docked, Screen.width <= 760);
            if (warning.Valid)
            {
                var area = new Rect((float)warning.X, (float)warning.Y,
                    (float)warning.Width, (float)warning.Height);
                Fill(area, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .88f));
                Edges(area, NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .45f));
                string banner = r.Navigation + " · " + r.Gear
                    + (game.Station.Supported ? " · F / pad Y: Hub services" : " · " + game.Station.Note);
                Label(new Rect(area.x + 6, area.y + 2, area.width - 12, 25), banner, hintText);
            }
            // Accepted notes render in the source center/big slots, not Game.Note diagnostics.
            DrawFlightBioHud(game, w, h, cockpit, safe);
            DrawPilotXpStrip(game, w, h, cockpit);
            DrawLootToasts(game, w, h);
            GUI.matrix = old;
            controls.Draw(app.ControlLegendRows(), Screen.width, Screen.height, scale);
        }
    }
}
