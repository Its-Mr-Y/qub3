using System;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // The browser holds the mapped 'board' action (default Tab / unchorded
    // View) to expose renderSB. This panel neither selects actors nor sends.
    public sealed class NativeMatchScoreboard
    {
        bool held, wasHeld, sectorHeld;
        int themeRevision = -1;
        GUIStyle head, allyHead, enemyHead, row, hint, columnHead, columnNumHead, ownRow, numRow, sectorRow, sectorHead, panelBox;
        Texture2D panelTex, ownTex;
        static Color BackdropColor => NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0xd8 / 255f);
        static Color AccentBarColor => NativeUiTheme.Accent;
        static Color AllyColor => NativeUiTheme.Secondary;
        static Color EnemyColor => NativeUiTheme.Danger;
        static Color InkColor => NativeUiTheme.Ink;
        static Color DimColor => NativeUiTheme.InkDim;
        static Color LineColor => NativeUiTheme.Border;
        const float PilotWidth = 300f, NumWidth = 56f, CapsWidth = 72f;
        Vector2 scroll;
        public bool Visible => held || sectorHeld;
        public void BeginFrame() { wasHeld = held; held = false; sectorHeld = false; }
        public void Retire() { held = wasHeld = sectorHeld = false; scroll = Vector2.zero; }
        public void Capture(Game game, bool boardHeld, bool focus, bool blocked, bool presentationReady)
        {
            held = game != null && MatchScoreLayout.CanShowHeld(game.Matches,
                game.Generation, game.Session.Generation, game.WorldEpoch, game.MatchMid,
                game.Sector, game.CompetitiveSupported, game.Session.Connected, game.Playing,
                game.World.Ready, presentationReady, focus, blocked, boardHeld);
            // Source renderSB ffa branch: Black Rim lists every pilot in the sector under one heading.
            sectorHeld = !held && game != null && boardHeld && focus && !blocked && presentationReady
                && SectorNotices.ScoreboardTitle(game.Sector) != null && game.Session.Connected && game.Playing
                && game.World.Ready && game.Generation == game.Session.Generation;
            if (!(held || sectorHeld) || !wasHeld) scroll = Vector2.zero;
        }
        public void Draw(Game game, bool focus, bool blocked, bool presentationReady, JObject catalog)
        {
            if (sectorHeld && game != null && game.Sector == "rim") { DrawSector(game, catalog); return; }
            if (!held || game == null || !MatchScoreLayout.CanShowHeld(game.Matches,
                game.Generation, game.Session.Generation, game.WorldEpoch, game.MatchMid,
                game.Sector, game.CompetitiveSupported, game.Session.Connected, game.Playing,
                game.World.Ready, presentationReady, focus, blocked, held)) return;
            float width = Mathf.Min(930, Mathf.Max(240, Screen.width - 24));
            float height = Mathf.Min(470, Mathf.Max(170, Screen.height - 24));
            var bounds = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            int depth = GUI.depth;
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                EnsureStyles();
                var match = game.Matches;
                GUI.depth = -110;
                NativeMenuSkin.Fill(new Rect(0, 0, Screen.width, Screen.height), BackdropColor);
                GUI.Box(bounds, GUIContent.none, panelBox);
                NativeMenuSkin.Fill(new Rect(bounds.x, bounds.y, width, 2), AccentBarColor);
                GUILayout.BeginArea(new Rect(bounds.x + 24, bounds.y + 24, width - 48, height - 48));
                string title = "MATCH SCOREBOARD · " + ArenaPresentation.ModeName(match.Mode);
                GUILayout.Label(title, NativeFonts.ForText(head, title));
                string objective = MatchScoreLayout.Objective(match);
                string timerHint = (match.SecondsKnown ? ArenaPresentation.Timer(match.Seconds) : "time unknown")
                    + (objective == null ? "" : " · " + objective);
                GUILayout.Label(timerHint, NativeFonts.ForText(hint, timerHint));
                scroll = GUILayout.BeginScrollView(scroll);
                DrawCells(GUIStyle.none, columnHead, true, match.Mode == "dom", "Pilot", "Loadout", "K", "A", "D", "Caps");
                foreach (int team in new[] { match.Team, 1 - match.Team })
                {
                    string wingHeader = (team == match.Team ? "YOUR WING · " : "ENEMY WING · ")
                        + (team == 0 ? match.Score0 : match.Score1);
                    var wingStyle = team == match.Team ? allyHead : enemyHead;
                    GUILayout.Label(wingHeader, NativeFonts.ForText(wingStyle, wingHeader));
                    foreach (var pilot in MatchScoreLayout.Wing(match, team))
                    {
                        string fit = null;
                        if (game.Ships.TryGetValue(pilot.Id, out var actor)
                            && actor.ScopeGeneration == game.Generation
                            && actor.ScopeWorldEpoch == game.WorldEpoch
                            && actor.ScopeMid == game.MatchMid
                            && actor.Team == pilot.Team && actor.Name == pilot.Name
                            && actor.Human == pilot.Human)
                            fit = MatchScoreLayout.Loadout(actor.Loadout, catalog);
                        DrawCells(pilot.Own ? ownRow : GUIStyle.none, row, false, match.Mode == "dom",
                            (pilot.Own ? "> " : "") + pilot.Name + (pilot.Human ? " · Pilot" : " · AI")
                                + (pilot.Alive ? "" : " · down"),
                            fit ?? "",
                            Num(pilot.Kills), Num(pilot.Assists), Num(pilot.Deaths), Num(pilot.Captures));
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.skin = priorSkin; GUI.depth = depth; }
        }

        // Shared by the match and sector tables; either may be the first one shown.
        void EnsureStyles()
        {
            if (head != null && ownRow != null && ownTex != null
                && panelBox != null && panelTex != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            if (ownTex != null) { UnityEngine.Object.Destroy(ownTex); ownTex = null; }
            if (panelTex != null) { UnityEngine.Object.Destroy(panelTex); panelTex = null; }
            head = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 19, wordWrap = true },
                NativeFonts.Face.OxaniumExtraBold);
            head.normal.textColor = InkColor;
            allyHead = new GUIStyle(head);
            enemyHead = new GUIStyle(head);
            allyHead.normal.textColor = AllyColor;
            enemyHead.normal.textColor = EnemyColor;
            row = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true },
                NativeFonts.Face.ChakraRegular);
            row.normal.textColor = InkColor;
            hint = NativeFonts.Apply(new GUIStyle(row) { fontSize = 12 }, NativeFonts.Face.ChakraRegular);
            hint.normal.textColor = DimColor;
            columnHead = NativeFonts.Apply(new GUIStyle(row) { fontSize = 13 }, NativeFonts.Face.ChakraRegular);
            columnHead.normal.textColor = DimColor;
            columnNumHead = NativeFonts.Apply(new GUIStyle(columnHead) { alignment = TextAnchor.MiddleRight },
                NativeFonts.Face.OxaniumSemiBold);
            numRow = NativeFonts.Apply(new GUIStyle(row) { alignment = TextAnchor.MiddleRight }, NativeFonts.Face.OxaniumExtraBold);
            numRow.normal.textColor = InkColor;
            ownRow = new GUIStyle(GUIStyle.none);
            ownTex = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            ownTex.SetPixel(0, 0, NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .22f));
            ownTex.Apply();
            ownRow.normal.background = ownTex;
            const int boxSize = 8;
            panelTex = new Texture2D(boxSize, boxSize, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var panelFill = NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, .92f);
            var panelEdge = LineColor;
            for (int y = 0; y < boxSize; y++)
                for (int x = 0; x < boxSize; x++)
                    panelTex.SetPixel(x, y, x == 0 || x == boxSize - 1 || y == 0 || y == boxSize - 1 ? panelEdge : panelFill);
            panelTex.Apply();
            panelBox = new GUIStyle(GUI.skin.box) { border = new RectOffset(1, 1, 1, 1), padding = new RectOffset(0, 0, 0, 0) };
            panelBox.normal.background = panelTex;
            sectorRow = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, richText = false },
                NativeFonts.Face.ChakraRegular);
            sectorRow.normal.textColor = InkColor;
            sectorHead = NativeFonts.Apply(new GUIStyle(sectorRow) { fontSize = 19 }, NativeFonts.Face.OxaniumExtraBold);
            sectorHead.normal.textColor = EnemyColor;
        }

        void DrawSector(Game game, JObject catalog)
        {
            float width = Mathf.Min(930, Mathf.Max(240, Screen.width - 24));
            float height = Mathf.Min(470, Mathf.Max(170, Screen.height - 24));
            var bounds = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
            int depth = GUI.depth;
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                EnsureStyles();
                GUI.depth = -110;
                NativeMenuSkin.Fill(new Rect(0, 0, Screen.width, Screen.height), BackdropColor);
                GUI.Box(bounds, GUIContent.none, panelBox);
                NativeMenuSkin.Fill(new Rect(bounds.x, bounds.y, width, 2), AccentBarColor);
                GUILayout.BeginArea(new Rect(bounds.x + 24, bounds.y + 24, width - 48, height - 48));
                string sectorTitle = SectorNotices.ScoreboardTitle(game.Sector);
                GUILayout.Label(sectorTitle, NativeFonts.ForText(sectorHead, sectorTitle));
                scroll = GUILayout.BeginScrollView(scroll);
                DrawCells(GUIStyle.none, columnHead, true, false, "Pilot", "Loadout", "K", "A", "D", "");
                var seen = new System.Collections.Generic.HashSet<string>();
                var rows = new System.Collections.Generic.List<RemoteShip>();
                foreach (var actor in game.Ships.Values)
                    if (actor.ScopeGeneration == game.Generation && actor.ScopeWorldEpoch == game.WorldEpoch
                        && actor.ScopeMid == game.MatchMid && !string.IsNullOrEmpty(actor.Name)
                        && actor.Npc == null && actor.Human != false && !game.RevealedDecoy(actor.Id)
                        && seen.Add(actor.Name)) rows.Add(actor);
                // Live renderSB ffa branch: sorted by kills, highest first.
                foreach (var actor in rows.OrderByDescending(a => a.Kills).ThenBy(a => a.Name, StringComparer.Ordinal))
                {
                    string fit = MatchScoreLayout.Loadout(actor.Loadout, catalog);
                    DrawCells(actor.Id == game.You ? ownRow : GUIStyle.none, sectorRow, false, false,
                        (actor.Id == game.You ? "> " : "") + actor.Name + " · Pilot",
                        fit ?? "", Num(actor.Kills), Num(actor.Assists), Num(actor.Deaths), "");
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.skin = priorSkin; GUI.depth = depth; }
        }

        // One table row: fixed pilot/number/caps columns, loadout takes the remaining width.
        // Caps column only for dom, matching live renderSB.
        void DrawCells(GUIStyle rowStyle, GUIStyle textStyle, bool header, bool dom, string pilot, string loadout,
            string kills, string assists, string deaths, string caps)
        {
            var numericStyle = header ? (columnNumHead ?? textStyle) : (numRow ?? textStyle);
            GUILayout.BeginHorizontal(rowStyle ?? GUIStyle.none);
            GUILayout.Label(pilot, NativeFonts.ForText(textStyle, pilot), GUILayout.Width(PilotWidth));
            GUILayout.Label(loadout, NativeFonts.ForText(textStyle, loadout), GUILayout.ExpandWidth(true));
            GUILayout.Label(kills, NativeFonts.ForText(numericStyle, kills), GUILayout.Width(NumWidth));
            GUILayout.Label(assists, NativeFonts.ForText(numericStyle, assists), GUILayout.Width(NumWidth));
            GUILayout.Label(deaths, NativeFonts.ForText(numericStyle, deaths), GUILayout.Width(NumWidth));
            if (dom) GUILayout.Label(caps, NativeFonts.ForText(numericStyle, caps), GUILayout.Width(CapsWidth));
            GUILayout.EndHorizontal();
        }

        static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
