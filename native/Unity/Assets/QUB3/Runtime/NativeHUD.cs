using System;
using Qub3.Native;
using Qub3.Native.ProposedTargetAdapter;
using Qub3.TargetProposal;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Native equivalent of _head.html .status/.abil, _partB.js hudDOM/drawHUD.
    // Pure readout conversion is in Core/HudReadout.cs. IMGUI draws no player controls.
    public sealed class NativeHUD : MonoBehaviour
    {
        NativeApp app;
        // The native-only panel reserves the exact source-sized card drawn below.
        public bool TryTargetCardBounds(out HudCollisionLayout.Box bounds)
        {
            bounds = default;
            if (app == null || app.IsOverlayOpen || cachedGame != app.CurrentGame || cached == null
                || Screen.width <= 760 || app.View == null || !app.View.FlightCamera) return false;
            Game game = cachedGame;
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
            bounds = HudCollisionLayout.TargetCard(Screen.width, Screen.height, shieldRow, throughRow);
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
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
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
        readonly Rect[] projectedLabels = new Rect[32];
        int projectedLabelCount;
        bool gameHubForGateLabels;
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
        readonly GUIContent measureContent = new GUIContent();
        GUIStyle gateText, gateDanger, capitalText, allyText;
        GUIStyle edgeBlue, edgeDanger, edgeEnemy, edgeAlly;
        static readonly Color GateBlue = Hex("#9fd8ff"), GateRed = Hex("#ff5a4a");
        Texture2D arrowTexture;
        HudReadout cached;
        Game cachedGame;
        float nextReadout;
        GUIStyle targetTitle, targetLine, targetSmall, targetCenterEnemy, targetCenterBright, targetLocked;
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
        GUIStyle arenaScore, arenaTime, arenaBeacon, arenaNav, arenaEdge;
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
            Box(new Rect(cx - 122, 14, 244, 57));
            arenaScore.normal.textColor = Ally;
            Label(new Rect(cx - 112, 20, 66, 43), arenaOwnText, arenaScore);
            arenaScore.normal.textColor = Enemy;
            Label(new Rect(cx + 46, 20, 66, 43), arenaEnemyText, arenaScore);
            if (arenaClock != null) Label(new Rect(cx - 45, 19, 90, 28), arenaClock, arenaTime);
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
                Label(new Rect(cx - 122, 47, 244, 14), arenaTitle, tiny);
            }
            if (state.Mode != "dom" || state.Beacons == null || state.Beacons.Count != 3) return;
            for (int i = 0; i < 3; i++)
            {
                var b = state.Beacons[i];
                float x = cx - 77 + 54 * i;
                var color = Hex(ArenaPresentation.Look(b, state.Team));
                if (b.State == 2) color.a = .55f + .45f * Mathf.Sin(Time.unscaledTime * 5);
                Box(new Rect(x, 84, 46, 32));
                arenaBeacon.normal.textColor = color;
                Label(new Rect(x, 86, 46, 24), arenaLetters[i], arenaBeacon);
                if (b.Progress != 0)
                    Fill(new Rect(x, 112, 46 * (float)Math.Abs(b.Progress), 3),
                        Hex(ArenaPresentation.ProgressColor(b, state.Team)));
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
                var color = Hex(ArenaPresentation.Look(b, game.Matches.Team));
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
                Label(new Rect(x - 28, y - 44, 56, 19), arenaLetters[i], arenaNav);
                Label(new Rect(x - 42, y - 30, 84, 17), arenaDistances[i], arenaNav);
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
                }
                cachedGame = app.CurrentGame;
                cached = HudReadout.From(cachedGame);
                nextReadout = Time.unscaledTime + .1f;
            }
        }

        GUIStyle text,
            dim,
            number,
            big,
            center,
            tiny,
            skillName,
            miningText;
        static readonly Color Panel = new Color(6f / 255, 9f / 255, 15f / 255, .6f);
        static readonly Color Line = Hex("#2b3540"),
            Ink = Hex("#e9eff1"),
            Muted = Hex("#93a1ad"),
            Ally = Hex("#3ee8d2"),
            ShieldColor = Hex("#5fb4ff"),
            BoostColor = Hex("#ffb35c"),
            Enemy = Hex("#ff5a4c");

        static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString(value, out Color color);
            return color;
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
        }

        void Styles()
        {
            if (text != null)
                return;
            text = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                clipping = TextClipping.Clip,
            };
            NativeFonts.Apply(text, NativeFonts.Face.OxaniumSemiBold);
            text.normal.textColor = Ink;
            dim = new GUIStyle(text) { fontSize = 12 };
            dim.normal.textColor = Muted;
            number = NativeFonts.Apply(
                new GUIStyle(text) { fontSize = 14, alignment = TextAnchor.MiddleRight },
                NativeFonts.Face.OxaniumExtraBold
            );
            big = NativeFonts.Apply(
                new GUIStyle(text) { fontSize = 30 },
                NativeFonts.Face.OxaniumExtraBold
            );
            center = NativeFonts.Apply(
                new GUIStyle(text) { alignment = TextAnchor.MiddleCenter },
                NativeFonts.Face.OxaniumExtraBold
            );
            tiny = new GUIStyle(center) { fontSize = 11 };
            tiny.normal.textColor = Muted;
            // Browser .ab span wraps long hull skill names inside the original .ab.sk 92px content box.
            skillName = new GUIStyle(tiny) { fontSize = 11, wordWrap = true };
            targetTitle = NativeFonts.Apply(new GUIStyle(text) { fontSize = 12 }, NativeFonts.Face.ChakraSemiBold);
            targetLine = NativeFonts.Apply(new GUIStyle(text) { fontSize = 12 }, NativeFonts.Face.ChakraRegular);
            targetSmall = new GUIStyle(targetLine) { fontSize = 11 };
            targetSmall.normal.textColor = Muted;
            targetCenterEnemy = new GUIStyle(targetLine) { alignment = TextAnchor.MiddleCenter };
            targetCenterEnemy.normal.textColor = Enemy;
            targetCenterBright = new GUIStyle(targetCenterEnemy);
            targetCenterBright.normal.textColor = Hex("#ffd23d");
            targetLocked = NativeFonts.Apply(new GUIStyle(targetCenterEnemy) { fontSize = 12 }, NativeFonts.Face.OxaniumExtraBold);
            targetLocked.normal.textColor = Hex("#ff2e2e");
            miningText = NativeFonts.Apply(new GUIStyle(center) { fontSize = 12 }, NativeFonts.Face.ChakraRegular);
            gateText = new GUIStyle(targetCenterEnemy);
            gateText.normal.textColor = Hex("#9fd8ff");
            gateDanger = new GUIStyle(targetCenterEnemy);
            gateDanger.normal.textColor = Hex("#ff5a4a");
            capitalText = new GUIStyle(targetCenterEnemy);
            capitalText.normal.textColor = Ally;
            allyText = new GUIStyle(targetCenterEnemy);
            allyText.normal.textColor = Ally;
            edgeBlue = NativeFonts.Apply(new GUIStyle(gateText), NativeFonts.Face.ChakraSemiBold);
            edgeDanger = NativeFonts.Apply(new GUIStyle(gateDanger), NativeFonts.Face.ChakraSemiBold);
            edgeEnemy = NativeFonts.Apply(new GUIStyle(targetCenterEnemy), NativeFonts.Face.ChakraSemiBold);
            edgeAlly = NativeFonts.Apply(new GUIStyle(allyText), NativeFonts.Face.ChakraSemiBold);
            arenaScore = NativeFonts.Apply(new GUIStyle(center) { fontSize = 34 }, NativeFonts.Face.OxaniumExtraBold);
            arenaTime = NativeFonts.Apply(new GUIStyle(center) { fontSize = 20 }, NativeFonts.Face.OxaniumSemiBold);
            arenaBeacon = NativeFonts.Apply(new GUIStyle(center) { fontSize = 16 }, NativeFonts.Face.OxaniumExtraBold);
            arenaNav = NativeFonts.Apply(new GUIStyle(center) { fontSize = 14 }, NativeFonts.Face.OxaniumExtraBold);
            arenaEdge = NativeFonts.Apply(new GUIStyle(center) { fontSize = 12 }, NativeFonts.Face.ChakraSemiBold);
            carryingText = NativeFonts.Apply(new GUIStyle(center) { fontSize = 11 }, NativeFonts.Face.ChakraRegular);
            carryingText.normal.textColor = Hex("#ffd27a");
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
            GUI.Label(r, value ?? "", NativeFonts.ForText(style, value));
        }

        void Gauge(float x, float y, string name, string value, double fraction, Color color)
        {
            Label(new Rect(x, y, 54, 19), name, text);
            Fill(new Rect(x + 60, y + 5, 175, 9), Hex("#1b2430"));
            Fill(
                new Rect(x + 60, y + 5, 175 * (float)Math.Max(0, Math.Min(1, fraction)), 9),
                color
            );
            Label(new Rect(x + 245, y, 41, 19), value, number);
        }

        static void Stroke(Vector2 a, Vector2 b, Color c, float thickness = 1.5f)
        {
            var diff = b - a;
            if (diff.sqrMagnitude < .0001f)
                return;
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - thickness / 2, diff.magnitude, thickness), c);
            GUI.matrix = saved;
        }

        static void Ring(Vector2 p, float radius, Color color, int segments = 48)
        {
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2 / segments,
                    b = (i + 1) * Mathf.PI * 2 / segments;
                Stroke(
                    p + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    p + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius,
                    color
                );
            }
        }

        void Radar(Game game, HudReadout r, float cx, float cy, float width, bool cockpit)
        {
            // _partB.js radar(): R0=min(78,W*.09); range=800; -Z forward.
            float rad = Mathf.Min(78, width * .09f),
                ry = rad * .6f;
            var bounds = new Rect(cx - rad, cy - ry, rad * 2, ry * 2);
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2 / 48,
                    b = (i + 1) * Mathf.PI * 2 / 48;
                Stroke(
                    new Vector2(cx + rad * Mathf.Cos(a), cy + ry * Mathf.Sin(a)),
                    new Vector2(cx + rad * Mathf.Cos(b), cy + ry * Mathf.Sin(b)),
                    new Color(1, 1, 1, .22f),
                    1
                );
            }
            Stroke(
                new Vector2(bounds.xMin, cy),
                new Vector2(bounds.xMax, cy),
                new Color(1, 1, 1, .22f),
                1
            );
            Stroke(
                new Vector2(cx, bounds.yMin),
                new Vector2(cx, bounds.yMax),
                new Color(1, 1, 1, .22f),
                1
            );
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
                    Color color = Hex(ArenaPresentation.Look(game.Matches.Beacons[i], game.Matches.Team));
                    Stroke(new Vector2(xx, (float)baseY), new Vector2(xx, yy), color * .7f);
                    arenaBeacon.normal.textColor = color;
                    Label(new Rect(xx - 10, yy - 8, 20, 18), arenaLetters[i], arenaBeacon);
                }
            }
            double arenaFrameSeconds = 0;
            bool sourceArenaRadar = ArenaCurrent(game) && app.View != null
                && app.View.TryHudFrame(game, out arenaFrameSeconds);
            int selectedArenaId = sourceArenaRadar && TryTargetShip(game, app.TargetFrame, out var selectedArenaShip)
                ? selectedArenaShip.Id : -1;
            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You) continue;
                V3 position;
                Color tint = Muted;
                float markerSize = 4;
                if (sourceArenaRadar)
                {
                    if (!ProjectedHudCues.TryActor(game, pair.Key, arenaFrameSeconds,
                        out _, out var pose, out bool enemy)) continue;
                    position = pose.P;
                    tint = enemy ? Enemy : Ally;
                    if (selectedArenaId == pair.Key) markerSize = 6;
                }
                else
                {
                    var pose = pair.Value.Pose(Time.realtimeSinceStartupAsDouble);
                    if (pose == null || !pose.Alive) continue;
                    position = pose.P;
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
                Fill(new Rect(x - markerSize / 2, y - markerSize / 2, markerSize, markerSize), tint);
            }
            Fill(new Rect(cx - 2, cy - 2, 4, 4), Ink);
            if (!cockpit)
                Label(
                    new Rect(cx - 80, cy + ry + 3, 160, 15),
                    "HDG " + (((int)Math.Floor(r.Heading + .5)) % 360).ToString("000") + "°",
                    tiny
                );
        }

        void Reticle(float cx, float cy)
        {
            // Forward reticle remains source-informed; full world-projected aim/heat is incomplete.
            var p = new Vector2(cx, cy);
            Ring(p, 15, new Color(1, 1, 1, .9f));
            Stroke(new Vector2(cx - 27, cy), new Vector2(cx - 20, cy), Ink);
            Stroke(new Vector2(cx + 20, cy), new Vector2(cx + 27, cy), Ink);
            Stroke(new Vector2(cx, cy - 27), new Vector2(cx, cy - 20), Ink);
            Stroke(new Vector2(cx, cy + 20), new Vector2(cx, cy + 27), Ink);
        }

        // Browser-local advisory only. Never show a fabricated shield, damage percentage,
        // lock or lead when their accepted/source-local inputs are absent.
        static readonly Color TargetPanel = new Color(6f / 255, 12f / 255, 20f / 255, .9f),
            TargetBright = Hex("#ffd23d"), TargetLock = Hex("#ff2e2e");
        static readonly Color TargetBar = new Color(0, 0, 0, .55f);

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

        // The original draws every admitted visible actor, not only the selected one.
        // A snapshot flag is latest-row evidence, never inferred from a pose or a name.
        void DrawProjectedShips(Game game, float scale, float w, float h)
        {
            if (!ProjectedCuesActive || !app.View.TryHudFrame(game, out double now)) return;
            // Bound identity-scoped display caches across long respawn/rejoin sessions.
            if (allyLabels.Count > 64) allyLabels.Clear();
            if (capitalLabels.Count > 64) capitalLabels.Clear();
            var cam = app.View.FlightCamera;
            var frame = app.TargetFrame;
            int selectedId = TryTargetShip(game, frame, out var selected) ? selected.Id : -1;
            foreach (var pair in game.Ships)
            {
                if (!ProjectedHudCues.TryActor(game, pair.Key, now, out var ship, out var pose,
                    out bool enemy) || !TargetHudGeometry.TryRadius(ship.Hull, out _)) continue;
                Vector3 world = app.View.Relative(pose.P);
                Vector3 point = cam.WorldToScreenPoint(world);
                double x = point.x / scale, y = h - point.y / scale;
                double distance = Vector3.Distance(cam.transform.position, world);
                bool selectedHere = pair.Key == selectedId;
                Color color = !enemy ? Ally : (ship.SnapshotFlags.Value & 512) != 0 ? TargetBright : Enemy;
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
                        Label(new Rect(p.x - 100, p.y + (float)halfSize + 24, 200, 18),
                            label.Text, carryingText);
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
                        // Source ally label has alpha .8 and y=SP.y+sz+13.
                        GUI.color = new Color(1, 1, 1, .8f);
                        Label(new Rect(p.x - 130, p.y + (float)halfSize + 9, 260, 19),
                            cachedName.Text, allyText);
                        GUI.color = Color.white;
                    }
                }
                else if (enemy)
                {
                    // Offscreen/behind only. No browser G.lockSet on wire: no pulse
                    // and no fabricated server lock set; selected stays locally selected.
                    Vector3 camera = cam.transform.InverseTransformPoint(world);
                    DrawEdge(camera.x, camera.y, w, h, color, selectedHere ? 1f : .75f, null, null);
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
                        projectedLabels[j].x, projectedLabels[j].y, projectedLabels[j].width))
                    { collide = true; break; }
                if (!collide) break;
                y += 18;
            }
            if (projectedLabelCount < projectedLabels.Length)
                projectedLabels[projectedLabelCount++] = new Rect(x, y, width, 0);
            return y;
        }

        float LabelWidth(string label, GUIStyle style, float w)
        {
            measureContent.text = label;
            // Actual installed Chakra font, not a per-Repaint GUIContent allocation.
            return Mathf.Min(style.CalcSize(measureContent).x, w - 64);
        }

        void Mark(Vector3 world, string label, Color color, GUIStyle style,
            Camera cam, float scale, float w, float h)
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
                bool gate = style == gateText || style == gateDanger;
                if (gate) ty = (float)HudCollisionLayout.SafeGateBaseline(tx, ty, width, w, h,
                    app.View.Cockpit, gameHubForGateLabels);
                if (gate && slotIndex < projectedLabelCount) projectedLabels[slotIndex].y = ty;
                Fill(new Rect(tx - width / 2 - 5, ty - 14, width + 10, 20),
                    new Color(4f / 255, 16f / 255, 22f / 255, gate ? .96f : .86f));
                Label(new Rect(tx - width / 2, ty - 17, width, 19), label, style);
            }
            else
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
            for (int i = 0; i < nav.Gates.Count; i++)
            {
                var gate = nav.Gates[i];
                double distance = (gate.Position - game.Predictor.State.Position).Length;
                if (double.IsNaN(distance) || double.IsInfinity(distance) || distance < 0) continue;
                int meters = TargetHudGeometry.DistanceLabel(distance);
                if (gateLabels[i] == null || gateMeters[i] != meters || gateNames[i] != gate.Destination)
                {
                    gateNames[i] = gate.Destination; gateMeters[i] = meters;
                    gateLabels[i] = SectorNavigation.GateLabel(gate.Destination, distance);
                }
                bool danger = gate.Destination == "rim";
                Mark(app.View.Relative(gate.Position), gateLabels[i],
                    danger ? GateRed : GateBlue, danger ? gateDanger : gateText,
                    cam, scale, w, h);
            }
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
            var edgeStyle = style == arenaNav ? arenaEdge : style == gateText ? edgeBlue : style == gateDanger ? edgeDanger
                : style == capitalText ? edgeAlly : edgeEnemy;
            float width = LabelWidth(label, edgeStyle, w);
            float x = (float)ProjectedHudCues.ArrowLabelX(ex, angle, width, w);
            int slotIndex = projectedLabelCount;
            float y = Slot(x, (float)ProjectedHudCues.ArrowLabelY(ey, angle, h), width);
            bool gate = style == gateText || style == gateDanger;
            if (gate) y = (float)HudCollisionLayout.SafeGateBaseline(x, y, width, w, h,
                app.View.Cockpit, gameHubForGateLabels);
            if (gate && slotIndex < projectedLabelCount) projectedLabels[slotIndex].y = y;
            Fill(new Rect(x - width / 2 - 4, y - 13, width + 8, 18),
                new Color(6f / 255, 9f / 255, 15f / 255, gate ? .96f : .85f));
            Label(new Rect(x - width / 2, y - 16, width, 19), label, edgeStyle);
        }

        void BuildArrowTexture()
        {
            arrowTexture = new Texture2D(16, 14, TextureFormat.RGBA32, false);
            arrowTexture.hideFlags = HideFlags.DontSave;
            arrowTexture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[16 * 14];
            for (int y = 0; y < 14; y++)
                for (int x = 0; x < 16; x++)
                {
                    float dx = x + .5f, dy = y + .5f - 7;
                    pixels[y * 16 + x] = new Color32(255, 255, 255,
                        (byte)(dx >= 0 && dx <= 16 && Mathf.Abs(dy) <= 7 * (16 - dx) / 16 ? 255 : 0));
                }
            arrowTexture.SetPixels32(pixels);
            arrowTexture.Apply(false, true);
        }

        void OnDestroy()
        {
            if (arrowTexture) Destroy(arrowTexture);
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
            if (Screen.width > 760 && ship.Name != null)
                TargetCard(game, ship, w);
            // Browser lead is projected independently of whether the selected ship is on-screen.
            DrawTargetLead(frame, cam, scale, h);
            if (!TargetHudGeometry.TryBracket(ship.Hull, distance, point.z,
                point.x / scale, h - point.y / scale, w, h, out double sz))
                return;
            var p = new Vector2(point.x / scale, h - point.y / scale);
            Color color = (ship.SnapshotFlags.Value & 512) != 0 ? TargetBright : Enemy;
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
            Label(new Rect(p.x - 130, p.y + (float)sz + 10, 260, 19), targetTextLabel,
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
                if (locked) Label(new Rect(p.x - 65, p.y - rr - 24, 130, 18), "LOCKED", targetLocked);
            }
        }

        void DrawTargetLead(AdvisoryResult frame, Camera cam, float scale, float h)
        {
            if (!frame.LeadPosition.HasValue) return;
            var point = cam.WorldToScreenPoint(app.View.Relative(frame.LeadPosition.Value));
            // Original leadPt marker has no 16px viewport gate; Unity clips its strokes.
            if (point.z <= 0 || float.IsNaN(point.x) || float.IsNaN(point.y)
                || float.IsInfinity(point.x) || float.IsInfinity(point.y)) return;
            var p = new Vector2(point.x / scale, h - point.y / scale);
            Stroke(p + new Vector2(0, -7), p + new Vector2(7, 0), Enemy, 1.6f);
            Stroke(p + new Vector2(7, 0), p + new Vector2(0, 7), Enemy, 1.6f);
            Stroke(p + new Vector2(0, 7), p + new Vector2(-7, 0), Enemy, 1.6f);
            Stroke(p + new Vector2(-7, 0), p + new Vector2(0, -7), Enemy, 1.6f);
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
                targetTextTitle = (ship.Name ?? "") +
                    (TargetHudGeometry.TryClassification(ship.Npc, ship.Human, out string classification)
                        ? " · " + classification : "");
                targetTextThrough = TargetHudGeometry.TryThroughPercent(primary, shield, out int a)
                    && TargetHudGeometry.TryThroughPercent(secondary, shield, out int b)
                    ? "Damage through shield: " + a + "% primary · " + b + "% secondary" : null;
            }
            bool knownShield = TargetHudGeometry.TryShield(shield, out string knownName);
            // CSS width:230 + two 12px pads + 2px border, shared with reservation.
            var card = HudCollisionLayout.LogicalTargetCard(w, knownShield, targetTextThrough != null);
            float x = (float)card.X, height = (float)card.Height;
            Fill(new Rect(x, 124, 256, height), TargetPanel);
            Fill(new Rect(x, 124, 2, height), Enemy);
            Label(new Rect(x + 14, 134, 230, 19), targetTextTitle, targetTitle);
            if (knownShield) Label(new Rect(x + 14, 154, 230, 19), knownName, targetLine);
            if (targetTextThrough != null)
                Label(new Rect(x + 14, 154 + (knownShield ? 20 : 0), 230, 19), targetTextThrough, targetSmall);
        }

        void Card(Rect rect, string heading, string body, string binding = null)
        {
            Box(rect);
            Label(new Rect(rect.x + 8, rect.y + 5, rect.width - 16, 20), heading, center);
            if (binding != null)
                Label(new Rect(rect.x + 8, rect.y + 24, rect.width - 16, 14), binding, tiny);
            Label(new Rect(rect.x + 8, rect.y + (binding == null ? 26 : 39),
                rect.width - 16, rect.height - (binding == null ? 30 : 40)), body, tiny);
        }

        // _partB.js hudDOM: the original three glyphs are binding text in <b>,
        // then the skill name in <span>. There is no per-skill pictogram in the flight HUD.
        // With no accepted optional metadata, do not paint a cooldown or call it READY.
        void SkillCard(Rect rect, SkillPresentation.Card card, string binding)
        {
            Box(rect);
            if (card != null && card.Fill.HasValue && card.Remaining > 0)
            {
                // Native dark overlay; source .cd grows upwards by remaining / total.
                float height = (float)(rect.height * card.Fill.Value);
                Fill(new Rect(rect.x + 1, rect.yMax - height, rect.width - 2, height),
                    new Color(0, 0, 0, .4f));
            }
            string caption = card == null ? "UNKNOWN" : card.State == "UNKNOWN" || card.State == "DESTROYED"
                ? card.State : card.Skill.Name;
            string seconds = card?.Countdown ?? "";
            // In the browser <b> is over <span>, both are over the .cd element.
            Label(new Rect(rect.x + 7, rect.y + 8, rect.width - 14, 18),
                seconds.Length == 0 ? binding : binding + " · " + seconds, center);
            Label(new Rect(rect.x + 7, rect.y + 31, rect.width - 14, 30), caption, skillName);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || app == null || app.IsOverlayOpen)
                return;
            Game game = app.CurrentGame;
            HudReadout r = cachedGame == game ? cached : null;
            if (r == null)
                return;
            Styles();
            // Fixed CSS pixels at 1280×720; letterbox aspect preserves widths on ultrawide.
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            if (scale <= 0)
                return;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * old;
            float w = Screen.width / scale,
                h = Screen.height / scale,
                cx = w * .5f;
            // Browser cockpit CSS hides .status/.abil; lead owns physical cockpit instruments.
            bool cockpit = app.View != null && app.View.Cockpit;
            if (!cockpit)
            {
                float x = 20,
                    y = h - 166; // three 19px gauges at 6px gaps + speed row, padding 12/14
                Box(new Rect(x, y, 330, 146));
                Gauge(x + 14, y + 12, "Shield", r.Shield, r.ShieldFill, ShieldColor);
                Gauge(x + 14, y + 37, "Hull", r.Hull, r.HullFill, r.LowHull ? Enemy : Ink);
                Gauge(x + 14, y + 62, "Boost", r.Boost, r.BoostFill, BoostColor);
                Label(new Rect(x + 14, y + 92, 90, 38), r.Speed, big);
                Label(new Rect(x + 98, y + 102, 36, 20), "m/s", dim);
                Label(new Rect(x + 144, y + 102, 140, 20), r.Throttle, dim);
                float right = w - 20;
                float skillY = (float)FlightHudGeometry.SkillTop(h, r.Hub);
                SkillCard(new Rect(right - 346, skillY, 110, (float)FlightHudGeometry.SkillHeight), game.Skills.Get(0), game.SkillRequestsSupported ? app.InputCardHint("flare") : "READ ONLY");
                SkillCard(new Rect(right - 228, skillY, 110, (float)FlightHudGeometry.SkillHeight), game.Skills.Get(1), game.SkillRequestsSupported ? app.InputCardHint("repair") : "READ ONLY");
                SkillCard(new Rect(right - 110, skillY, 110, (float)FlightHudGeometry.SkillHeight), game.Skills.Get(2), game.SkillRequestsSupported ? app.InputCardHint("skill") : "READ ONLY");
                // Safe Hub CSS hides .wrow. Names from the negotiated exact source catalog; no guessed heat.
                if (!r.Hub)
                {
                    game.Ships.TryGetValue(game.You, out var localShip);
                    string primary = WeaponReadout.CatalogName(
                        localShip?.Loadout,
                        "wep",
                        StationUI.Catalog,
                        "WEAPONS",
                        game.Station.Supported
                    );
                    string secondary = WeaponReadout.CatalogName(
                        localShip?.Loadout,
                        "wep2",
                        StationUI.Catalog,
                        "WEAPONS",
                        game.Station.Supported
                    );
                    string shield = WeaponReadout.CatalogName(
                        localShip?.Loadout,
                        "shd",
                        StationUI.Catalog,
                        "SHIELDS",
                        game.Station.Supported
                    );
                    if (game.Weapons.Known)
                    {
                        if (game.Weapons.PrimaryHot)
                            primary += " · hot";
                        if (game.Weapons.SecondaryHot)
                            secondary += " · hot";
                    }
                    Card(
                        new Rect(
                            right - 252,
                            (float)FlightHudGeometry.WeaponTop(h),
                            120,
                            (float)FlightHudGeometry.WeaponHeight
                        ),
                        primary,
                        secondary,
                        app.InputCardHint("fire1") + " / " + app.InputCardHint("fire2")
                    );
                    Card(
                        new Rect(
                            right - 128,
                            (float)FlightHudGeometry.WeaponTop(h),
                            120,
                            (float)FlightHudGeometry.WeaponHeight
                        ),
                        "SHIELD",
                        shield
                    );
                }
            }
            // Preserve native non-Hub cargo visibility; original CSS also shows Hub
            // and hides cockpit cargo. This narrow layout fix does not change that policy.
            if (!r.Hub && !CompetitiveMatchState.Arena(game.Sector))
            {
                var cargo = new Rect(cx - 160, (float)HudLayoutIntent.CargoTop, 320, (float)HudLayoutIntent.CargoHeight);
                Box(cargo);
                Label(new Rect(cargo.x + 8, 15, 304, 20), r.Cargo, center);
                Fill(new Rect(cargo.x + 10, 37, 300, 6), Line);
                Fill(new Rect(cargo.x + 10, 37, 300 * (float)r.CargoFill, 6), Ally);
                string material = game.TryMiningCargoText(out var acceptedMaterials) ? acceptedMaterials : null;
                Label(new Rect(cargo.x + 10, 44, 300, 15),
                    r.CargoFill < 1 && material != null ? material : r.CargoState, tiny);
            }
            DrawArenaScore(game, cx);
            Radar(
                game,
                r,
                cx,
                cockpit ? h * .62f : h - Mathf.Min(78, w * .09f) * .62f - 22,
                w,
                cockpit
            );
            Reticle(cx, h * .5f);
            DrawProjectedShips(game, scale, w, h);
            TargetReadout(game, scale, w, h);
            DrawProjectedGates(game, scale, w, h);
            DrawArenaMarkers(game, scale, w, h);
            // Original sector target text is at rx, ry + 46: center + 18px.
            // Unknown XP, fish state or query never becomes a guessed ore readout.
            string mining = null, miningColor = null;
            bool miningKnown = !r.Hub && app.TryMiningReadout(out mining, out miningColor);
            if (miningKnown && mining != null)
            {
                miningText.normal.textColor = Hex(miningColor ?? "#e9eff1");
                Label(new Rect(cx - 190, h * .5f + 16, 380, 22), mining, miningText);
            }
            if (game.LocalAlive)
            {
                // Source G.cur is local input presentation, not a network-authority field.
                FlightHudGeometry.Cursor(
                    w,
                    h,
                    app.FlightCursorX,
                    app.FlightCursorY,
                    out double px,
                    out double py,
                    out double radius
                );
                Ring(new Vector2(cx, h * .5f), (float)radius, new Color(1, 1, 1, .18f), 96);
                Ring(new Vector2((float)px, (float)py), 6, Ally, 24);
                var cursorLine = Ally;
                cursorLine.a = .25f;
                Stroke(
                    new Vector2(cx, h * .5f),
                    new Vector2((float)px, (float)py),
                    cursorLine,
                    1.6f
                );
            }
            // Browser engineHUD: empty in ordinary Hub flight, but docking
            // guidance and engines-off remain visible. Do not draw a persistent
            // gear banner through the normal chase ship.
            bool engineOffHint = r.Engine.StartsWith("ENGINES OFF", StringComparison.Ordinal);
            var warning = HudCollisionLayout.EngineWarning(w, h, cockpit, app.IsOverlayOpen,
                engineOffHint || (r.Hub && game.Docked), Screen.width <= 760);
            if (warning.Valid)
            {
                var area = new Rect((float)warning.X, (float)warning.Y,
                    (float)warning.Width, (float)warning.Height);
                Box(area);
                string hint = engineOffHint ? r.Engine : r.Gear
                    + (game.Station.Supported ? " · F / pad Y: Hub services" : " · " + game.Station.Note);
                Label(new Rect(area.x + 6, area.y + 2, area.width - 12, 25),
                    r.Navigation + " · " + hint, center);
            }
            // Accepted notes render in the source center/big slots, not Game.Note diagnostics.
            GUI.matrix = old;
        }
    }
}
