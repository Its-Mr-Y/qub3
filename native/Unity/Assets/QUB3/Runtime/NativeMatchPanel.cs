using System;
using System.Linq;
using UnityEngine;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // IMGUI native panel: no browser/webview, no client-created results or ranks.
    public sealed class NativeMatchPanel
    {
        string mode = "tdm";
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Semantic activation of this panel's PRACTICE button when IMGUI has no
        // navigable focus target. Only a visible, admitted Hub panel may invoke it.
        // This calls the identical public callback as GUILayout.Button, not a socket.
        public bool ActivatePracticeForSmoke(Game game)
        {
            if (game == null || !game.CompetitiveSupported || !game.Session.Connected
                || game.Sector != "hub" || !game.Playing || !game.LocalAlive || !game.World.Ready
                || game.Matches.InMatch || game.Matches.Finished != null || game.Matches.Queued)
                return false;
            return game.MatchControl("practice", mode == "dom" ? "dom" : "tdm");
        }
#endif
        public void Draw(Game game)
        {
            if (game == null || !game.CompetitiveSupported || !game.Session.Connected) return;
            var state = game.Matches;
            GUILayout.Space(10);
            GUILayout.Label("MATCH / PRACTICE / RANKED / DUEL");
            if (state.Finished != null)
            {
                var r = state.Finished;
                GUILayout.Label((r.Outcome == 1 ? "VICTORY" : r.Outcome == 0 ? "DEFEAT" : "DRAW")
                    + (r.Forfeit ? " · FORFEIT" : "") + " · " + ArenaPresentation.ModeName(r.Mode));
                GUILayout.Label(r.Practice ? (r.Trial != null ? "Ship trial" : r.Mode == "duel" ? "Hub duel" : r.Skirmish ? "Unranked skirmish" : "Practice")
                    + " · no rating change" : "Accepted rating " + r.Rating + " (" + (r.Delta >= 0 ? "+" : "") + r.Delta + ") · "
                    + (r.Rating - (long)r.Delta >= 0 && r.Rating - (long)r.Delta <= int.MaxValue
                        && ArenaPresentation.Tier((int)(r.Rating - (long)r.Delta)) != ArenaPresentation.Tier(r.Rating)
                        ? (r.Delta > 0 ? "Promoted to " : "Dropped to ") : "") + ArenaPresentation.Tier(r.Rating));
                GUILayout.Label("+" + r.Credits + " credits · " + r.TotalCredits + " total");
                foreach (int team in new[] { r.Team, 1 - r.Team })
                {
                    GUILayout.Label((team == r.Team ? "YOUR WING" : "ENEMY WING") + " · " + (team == 0 ? r.Score0 : r.Score1));
                    foreach (var row in r.Rows.Where(row => row.Team == team).OrderByDescending(row => row.Kills))
                        GUILayout.Label((row.Own ? "> " : "") + row.Name + (row.Human ? " · pilot" : " · AI")
                            + "  K " + row.Kills + "  A " + row.Assists + "  D " + row.Deaths
                            + (r.Mode == "dom" ? "  Caps " + row.Captures : "") + "  Dmg "
                            + (Math.Floor(row.Damage / 100.0 + .5) / 10).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "k");
                }
                GUILayout.Label("Return to Hub via reconnect; no replay or rating is inferred.");
                return;
            }
            if (state.InMatch)
            {
                GUILayout.Label(ArenaPresentation.ModeName(state.Mode) + " · "
                    + (state.Team == 0 ? state.Score0 : state.Score1) + "–"
                    + (state.Team == 0 ? state.Score1 : state.Score0) + " · "
                    + (state.SecondsKnown ? ArenaPresentation.Timer(state.Seconds) : "time unknown")
                    + " · countdown " + state.Countdown);
                GUILayout.Label("Leaving concedes ranked matches and duels. The server determines the result.");
                if (state.Leaving) GUILayout.Label("Awaiting server leave / forfeit result…");
                else if (GUILayout.Button("LEAVE MATCH / CONCEDE")) game.MatchControl("leave");
                return;
            }
            if (game.Sector != "hub" || !game.Playing || !game.LocalAlive || !game.World.Ready) return;
            if (state.Queued)
            {
                GUILayout.Label(state.QueueMode == "solo" ? "Waiting for a human opponent · no bots/countdown"
                    : state.QueueCount + " pilots · launching in " + (state.QueueSeconds?.ToString() ?? "…") + " s");
                if (GUILayout.Button("CANCEL SEARCH")) game.MatchControl("cancel");
            }
            else
            {
                GUILayout.BeginHorizontal();
                foreach (var option in new[] { "tdm", "dom", "any" })
                    if (GUILayout.Button((mode == option ? "> " : "") + option.ToUpperInvariant())) mode = option;
                GUILayout.EndHorizontal();
                if (GUILayout.Button("FIND RANKED ARENA")) game.MatchControl("queue", mode);
                if (GUILayout.Button("FIND HUMAN 1v1")) game.MatchControl("queue", "solo");
                if (GUILayout.Button("PRACTICE (AI)")) game.MatchControl("practice", mode == "dom" ? "dom" : "tdm");
            }
            if (state.Challenge != null)
            {
                GUILayout.Label(state.Challenge.Incoming ? state.Challenge.From + " challenges you" : "Challenge sent to " + state.Challenge.To);
                if (state.Challenge.Incoming && GUILayout.Button("ACCEPT DUEL")) game.MatchControl("duelaccept");
                if (GUILayout.Button(state.Challenge.Incoming ? "DECLINE DUEL" : "CANCEL CHALLENGE")) game.MatchControl("duelcancel");
            }
            else if (!state.Queued)
            {
                GUILayout.Label("Hub duels · challenge another available pilot:");
                foreach (var ship in game.Ships.Values.OrderBy(s => s.Id))
                    if (ship.Id != game.You && ship.Id > 0 && ship.Human == true && (ship.SnapshotFlags.GetValueOrDefault() & 1) != 0)
                        if (GUILayout.Button("CHALLENGE " + ship.Name)) game.MatchControl("duelchallenge", pilot: ship.Id);
            }
        }
    }
}
