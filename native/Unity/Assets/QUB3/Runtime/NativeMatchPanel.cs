using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // IMGUI native panel: no browser/webview, no client-created results or ranks.
    public sealed class NativeMatchPanel
    {
        // Arena queue mode, chosen by the flight-deck Arena accordion (live default "any").
        // Saved in PlayerPrefs; missing or unknown stored values fall back to "any".
        const string ModePrefKey = "qub3.arenaMode";
        // Read on first use: NativeApp builds this panel in a field initializer, where Unity forbids PlayerPrefs.
        string mode;
        public string Mode
        {
            get => mode ??= AcceptMode(PlayerPrefs.GetString(ModePrefKey, "any"));
            set
            {
                string next = AcceptMode(value);
                if (next == Mode) return;
                mode = next;
                PlayerPrefs.SetString(ModePrefKey, mode);
                PlayerPrefs.Save();
            }
        }

        static string AcceptMode(string value) =>
            value == "any" || value == "tdm" || value == "dom" ? value : "any";
        // Host row factory (id, caption, activate): mouse and keyboard/pad share one button.
        public Action<string, string, Action> Row;
        readonly MatchLeaveConfirm leave = new MatchLeaveConfirm();
        public void ResetLeaveConfirm() => leave.Reset();
        static Color Ally => NativeUiTheme.Secondary;
        static Color Enemy => NativeUiTheme.Danger;
        static Color OwnRow => NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .22f);
        static Color CreditsGold => NativeUiTheme.Gold;
        static Color Ink => NativeUiTheme.Ink;
        static Color Dim => NativeUiTheme.InkDim;
        int themeRevision = -1;
        GUIStyle wingBase, allyWing, enemyWing;
        // Sized, coloured copies of skin styles for the result block, cached per source style.
        readonly Dictionary<(GUIStyle, int, Color), GUIStyle> tints = new Dictionary<(GUIStyle, int, Color), GUIStyle>();
        static Texture2D ownTexture;
        static GUIStyle ownStyle;
        static int ownThemeRevision = -1;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Semantic activation of this panel's PRACTICE button when IMGUI has no
        // navigable focus target. Only a visible, admitted Hub panel may invoke it.
        // This calls the identical public callback as GUILayout.Button, not a socket.
        public bool ActivatePracticeForSmoke(Game game)
        {
            if (game == null || !game.CompetitiveSupported || !game.Session.Connected
                || game.Sector != "hub" || !game.Playing || !game.LocalAlive || !game.World.Ready
                || game.Matches.InMatch || game.Matches.Finished != null || game.Matches.Queued
                || game.Matches.PendingAction != null)
                return false;
            return game.MatchControl("practice", Mode == "dom" ? "dom" : "tdm");
        }
#endif
        // Result and in-match blocks only; the lobby lives in the flight-deck accordions.
        public void Draw(Game game)
        {
            if (game == null || !game.CompetitiveSupported || !game.Session.Connected) return;
            GUILayout.Space(10);
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            DrawBlock(game);
            GUILayout.EndVertical();
        }

        void DrawBlock(Game game)
        {
            if (themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                tints.Clear();
                wingBase = allyWing = enemyWing = null;
            }
            var state = game.Matches;
            if (state.Finished != null)
            {
                var r = state.Finished;
                bool wide = Screen.width >= 640;
                var dim = Tint(NativeMenuSkin.Note, Dim, 13);
                var cell = Tint(NativeMenuSkin.Note, Ink, 14);
                string title = r.Outcome == 1 ? "Victory" : r.Outcome == 0 ? "Defeat" : "Draw";
                string headingText = title + (r.Forfeit ? " · Forfeit" : "");
                GUILayout.Label(headingText, NativeFonts.ForText(
                    Tint(NativeMenuSkin.Title, r.Outcome == 1 ? Ally : r.Outcome == 0 ? Enemy : Ink, wide ? 52 : 40), headingText));
                if (r.Practice)
                    Note((r.Trial != null ? "Ship trial" : r.Mode == "duel" ? "Hub duel" : r.Skirmish ? "Unranked skirmish" : "Practice")
                        + ": no rating change", dim);
                else
                {
                    string tier = (r.Rating - (long)r.Delta >= 0 && r.Rating - (long)r.Delta <= int.MaxValue
                        && ArenaPresentation.Tier((int)(r.Rating - (long)r.Delta)) != ArenaPresentation.Tier(r.Rating)
                        ? (r.Delta > 0 ? "Promoted to " : "Dropped to ") : "") + ArenaPresentation.Tier(r.Rating);
                    GUILayout.BeginHorizontal();
                    Big(r.Rating + MatchLeaveConfirm.RatingSuffix(r.Mode), Ink, 40);
                    Big((r.Delta >= 0 ? "+" : "") + r.Delta, r.Delta >= 0 ? Ally : Enemy, 22);
                    Note(tier, dim);
                    GUILayout.EndHorizontal();
                }
                GUILayout.BeginHorizontal();
                Big("+" + r.Credits + " credits", CreditsGold, 20);
                Note(r.TotalCredits + " total", dim);
                GUILayout.EndHorizontal();

                // Team tables: side by side on wide screens, stacked on narrow ones (live .teams breakpoint 640px).
                bool stack = !wide;
                if (!stack) GUILayout.BeginHorizontal();
                foreach (int team in new[] { r.Team, 1 - r.Team })
                {
                    bool ours = team == r.Team;
                    GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                    Wing((ours ? "Your wing" : "Enemy wing") + " · " + (team == 0 ? r.Score0 : r.Score1), ours);
                    GUILayout.BeginHorizontal();
                    Cell("Pilot", dim);
                    Cell("", dim, 40);
                    Cell("K", dim, 36);
                    Cell("A", dim, 36);
                    Cell("D", dim, 36);
                    if (r.Mode == "dom") Cell("Caps", dim, 44);
                    Cell("Dmg", dim, 60);
                    GUILayout.EndHorizontal();
                    foreach (var row in r.Rows.Where(row => row.Team == team).OrderByDescending(row => row.Kills))
                    {
                        GUILayout.BeginHorizontal(row.Own ? OwnRowStyle() : GUIStyle.none);
                        Cell(row.Name, cell);
                        Cell(row.Human ? "Pilot" : "AI", dim, 40);
                        Cell(row.Kills.ToString(), cell, 36);
                        Cell(row.Assists.ToString(), cell, 36);
                        Cell(row.Deaths.ToString(), cell, 36);
                        if (r.Mode == "dom") Cell(row.Captures.ToString(), cell, 44);
                        Cell((Math.Floor(row.Damage / 100.0 + .5) / 10).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k",
                            cell, 60);
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.EndVertical();
                }
                if (!stack) GUILayout.EndHorizontal();

                if (game.MatchResultPending)
                {
                    Note("Please wait…");
                    return;
                }
                if (r.Trial != null && r.Mode != "duel" && !game.TrialSupported)
                    Note("Ship trials are unavailable on this server.");
                else Row("result-again", MatchResultActions.AgainLabel(r), () => game.MatchResultAction(true, Mode));
                Row("result-menu", "MENU", () => game.MatchResultAction(false));
                return;
            }
            if (!state.InMatch) leave.Reset();
            if (state.InMatch)
            {
                Note(ArenaPresentation.ModeName(state.Mode) + " · "
                    + (state.Team == 0 ? state.Score0 : state.Score1) + "–"
                    + (state.Team == 0 ? state.Score1 : state.Score0) + " · "
                    + (state.SecondsKnown ? ArenaPresentation.Timer(state.Seconds) : "time unknown")
                    + " · countdown " + state.Countdown, NativeMenuSkin.Heading);
                // The menu is an overlay; score and rows come exclusively from the
                // current admitted MID. A local clock is never match authority.
                if (!state.Leaving && state.Current(game.Generation, game.WorldEpoch, game.MatchMid)
                    && game.Generation == game.Session.Generation && game.World.Ready)
                {
                    var objective = MatchScoreLayout.Objective(state);
                    if (objective != null) Note(objective);
                    if (state.LiveRows != null)
                        foreach (int team in new[] { state.Team, 1 - state.Team })
                        {
                            Wing((team == state.Team ? "YOUR WING" : "ENEMY WING") + " · "
                                + (team == 0 ? state.Score0 : state.Score1), team == state.Team);
                            foreach (var row in MatchScoreLayout.Wing(state, team))
                                Note(MatchScoreLayout.Pilot(row, state.Mode == "dom"));
                        }
                }
                Note(MatchLeaveConfirm.Note(state.Mode, state.Practice, state.Trial));
                double now = Clock.Milliseconds / 1000.0;
                if (state.Leaving) Note("Leaving…");
                else
                {
                    string label = MatchLeaveConfirm.Label(state.Mode, state.Practice, state.Trial);
                    bool needsConfirm = MenuParity.NeedsConfirm(label);
                    Row("match-leave", needsConfirm && leave.Armed(now) ? "CLICK AGAIN TO CONFIRM"
                        : label.ToUpperInvariant(), () =>
                    {
                        if (!needsConfirm || leave.Click(Clock.Milliseconds / 1000.0)) game.MatchControl("leave");
                    });
                }
            }
        }

        // Body copy uses the skin note style; ForText swaps in a fallback font for glyphs
        // (·, –, …) and player names that the preferred face cannot draw.
        static void Note(string text, GUIStyle style = null) =>
            GUILayout.Label(text, NativeFonts.ForText(style ?? NativeMenuSkin.Note, text));

        void Big(string text, Color color, int size) =>
            GUILayout.Label(text, NativeFonts.ForText(Tint(NativeMenuSkin.Title, color, size), text));

        // Table cell: fixed width for numeric columns, flexible for the pilot name.
        static void Cell(string text, GUIStyle style, float width = 0f)
        {
            if (width > 0f) GUILayout.Label(text, NativeFonts.ForText(style, text), GUILayout.Width(width));
            else GUILayout.Label(text, NativeFonts.ForText(style, text), GUILayout.ExpandWidth(true));
        }

        static GUIStyle OwnRowStyle()
        {
            if (ownStyle == null || ownTexture == null || ownThemeRevision != NativeUiTheme.Revision)
            {
                ownThemeRevision = NativeUiTheme.Revision;
                if (ownTexture != null) UnityEngine.Object.Destroy(ownTexture);
                ownTexture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                ownTexture.SetPixel(0, 0, OwnRow);
                ownTexture.Apply();
                ownStyle = new GUIStyle { normal = { background = ownTexture } };
            }
            return ownStyle;
        }

        void Wing(string text, bool ours)
        {
            if (wingBase != NativeMenuSkin.Heading || allyWing == null)
            {
                wingBase = NativeMenuSkin.Heading;
                allyWing = new GUIStyle(wingBase) { wordWrap = false };
                allyWing.normal.textColor = allyWing.hover.textColor = Ally;
                enemyWing = new GUIStyle(wingBase) { wordWrap = false };
                enemyWing.normal.textColor = enemyWing.hover.textColor = Enemy;
            }
            GUILayout.Label(text, NativeFonts.ForText(ours ? allyWing : enemyWing, text));
        }

        GUIStyle Tint(GUIStyle source, Color color, int size)
        {
            var key = (source, size, color);
            if (!tints.TryGetValue(key, out GUIStyle style))
            {
                style = new GUIStyle(source) { wordWrap = false, fontSize = size };
                style.normal.textColor = style.hover.textColor = color;
                tints[key] = style;
            }
            return style;
        }
    }
}
