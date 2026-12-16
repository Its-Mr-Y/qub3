using System;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Ranked arena queues, Hub duels and the two-team Crucible Warfront.
    public sealed partial class NativeMmoPanel
    {
        Vector2 pvpScroll;

        public static void ResolveRankTier(int rating, out string tierName, out Color tierColor, out int floorRating, out int nextRating)
        {
            if (rating >= 1500)
            {
                tierName = "APEX";
                tierColor = new Color(0.45f, 0.95f, 0.85f, 1f);
                floorRating = 1500;
                nextRating = 2000;
            }
            else if (rating >= 1300)
            {
                tierName = "ACE";
                tierColor = new Color(1f, 0.42f, 0.29f, 1f);
                floorRating = 1300;
                nextRating = 1500;
            }
            else if (rating >= 1100)
            {
                tierName = "VANGUARD";
                tierColor = new Color(1f, 0.82f, 0.48f, 1f);
                floorRating = 1100;
                nextRating = 1300;
            }
            else if (rating >= 900)
            {
                tierName = "WINGMAN";
                tierColor = new Color(0.31f, 0.82f, 0.77f, 1f);
                floorRating = 900;
                nextRating = 1100;
            }
            else
            {
                tierName = "CADET";
                tierColor = new Color(0.55f, 0.64f, 0.74f, 1f);
                floorRating = 600;
                nextRating = 900;
            }
        }

        void DrawPvpDirectorTab(Game game, Rect area)
        {
            var m = game.Matches;
            var prof = game.Station?.GuideProfile ?? game.Station?.Profile;
            int teamRating = (int?)prof?["rating"] ?? 1000;
            int soloRating = (int?)prof?["solo"]?["rating"] ?? 1000;
            int wins = (int?)prof?["w"] ?? 0;
            int losses = (int?)prof?["l"] ?? 0;
            int soloMatches = (int?)prof?["solo"]?["matches"] ?? 0;
            bool inQueue = m != null && m.Queued;
            bool inArena = CompetitiveMatchState.Arena(game.Sector);
            bool inLobby = !inArena && game.Sector != "tut";
            bool follower = game.Social != null && game.Social.Code != null && !game.Social.Leader;
            bool partyBlockedSolo = MatchLoadoutPreview.SoloBlocked(game.Social != null ? game.Social.Members.Count : 0);

            ResolveRankTier(teamRating, out string teamTier, out Color teamCol, out int teamFloor, out int teamNext);
            ResolveRankTier(soloRating, out string soloTier, out Color soloCol, out int soloFloor, out int soloNext);

            float contentH = 690f;
            pvpScroll = GUI.BeginScrollView(area, pvpScroll, new Rect(0f, 0f, area.width - 18f, contentH));
            float w = area.width - 22f;
            float y = 0f;

            // ── 1. Competitive Rank & Live Queue Header Card ──
            Rect rankCard = new Rect(0f, y, w, 98f);
            GUI.Box(rankCard, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(rankCard.x, rankCard.y, 4f, rankCard.height), teamCol);

            float halfTop = (w - 36f) * 0.5f;
            // Team 5v5 Track
            GUI.Label(new Rect(14f, y + 8f, halfTop, 22f),
                "5v5 ARENA RANK  ·  " + teamTier + " (" + teamRating + ")",
                NativeFonts.ForText(sectionStyle, teamTier));
            float teamProg = Mathf.Clamp01((float)(teamRating - teamFloor) / Mathf.Max(1, teamNext - teamFloor));
            DrawProgressBar(new Rect(14f, y + 32f, halfTop - 10f, 18f), teamProg,
                teamRating + " / " + teamNext + "  (" + wins + "W - " + losses + "L)");
            GUI.Label(new Rect(14f, y + 54f, halfTop, 18f),
                "Normalized Arena · All 9 weapon families unlocked · Zero gear advantage",
                NativeFonts.ForText(dimStyle, "Normalized Arena"));

            // Solo 1v1 Track
            float rx = 24f + halfTop;
            GUI.Label(new Rect(rx, y + 8f, halfTop, 22f),
                "1v1 DUEL RANK  ·  " + soloTier + " (" + soloRating + ")",
                NativeFonts.ForText(sectionStyle, soloTier));
            float soloProg = Mathf.Clamp01((float)(soloRating - soloFloor) / Mathf.Max(1, soloNext - soloFloor));
            DrawProgressBar(new Rect(rx, y + 32f, halfTop - 10f, 18f), soloProg,
                soloRating + " / " + soloNext + "  (" + soloMatches + " matches)");
            GUI.Label(new Rect(rx, y + 54f, halfTop, 18f),
                "Humans only · First to 5 kills · Pure pilot skill",
                NativeFonts.ForText(dimStyle, "Humans only"));

            if (inQueue)
            {
                string qMsg = MatchLoadoutPreview.LobbyMessage(m.QueueMode, m.QueueCount, m.QueueSeconds);
                GUI.Label(new Rect(14f, y + 74f, w - 180f, 20f), "● ACTIVE QUEUE: " + qMsg, NativeFonts.ForText(bodyStyle, qMsg));
                if (GUI.Button(new Rect(w - 154f, y + 71f, 142f, 22f), "CANCEL QUEUE", dangerBtnStyle))
                {
                    game.MatchControl("cancel");
                    ShowStatus("Left PvP queue.");
                }
            }
            else
            {
                GUI.Label(new Rect(14f, y + 74f, w - 28f, 20f),
                    "Tip: You can keep flying, docking, or managing your Bio-Lab while queued — the Queue Pill stays pinned at top-center.",
                    NativeFonts.ForText(dimStyle, "Tip"));
            }
            y += 108f;

            // ── 2. 4-Mode PvP Director (2x2 Grid) ──
            float gap = 12f;
            float colW = (w - gap) * 0.5f;
            float row1H = 216f;

            // Card A: RANKED 1v1 DUEL
            Rect c1 = new Rect(0f, y, colW, row1H);
            GUI.Box(c1, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(c1.x, c1.y, c1.width, 3f), soloCol);
            GUI.Label(new Rect(c1.x + 14f, c1.y + 10f, colW - 28f, 22f),
                "1. RANKED 1v1 DUEL", NativeFonts.ForText(sectionStyle, "RANKED 1v1"));
            GUI.Label(new Rect(c1.x + 14f, c1.y + 34f, colW - 28f, 18f),
                "HUMANS ONLY · BASE STATS · FIRST TO 5 KILLS · 5 MIN",
                NativeFonts.ForText(dimStyle, "HUMANS ONLY"));
            GUI.Label(new Rect(c1.x + 14f, c1.y + 56f, colW - 28f, 54f),
                "Head-to-head competitive ladder match. Waits for a real human opponent with equalized hulls and all 9 weapons unlocked. Leaving forfeits rating.",
                NativeFonts.ForText(bodyStyle, "Head-to-head"));

            bool queuedSolo = inQueue && m.QueueMode == "solo";
            if (queuedSolo)
            {
                if (GUI.Button(new Rect(c1.x + 14f, c1.y + 132f, colW - 28f, 40f), "CANCEL 1v1 SEARCH", dangerBtnStyle))
                    game.MatchControl("cancel");
            }
            else
            {
                GUI.enabled = inLobby && !inQueue && !partyBlockedSolo && !follower;
                if (GUI.Button(new Rect(c1.x + 14f, c1.y + 132f, colW - 28f, 40f), "QUEUE RANKED 1v1", accentBtnStyle))
                {
                    game.MatchControl("queue", "solo");
                    ShowStatus("Searching for Ranked 1v1 human opponent...");
                }
                GUI.enabled = true;
            }
            string soloHint = partyBlockedSolo
                ? "Solo queue only — leave your party to queue 1v1."
                : follower ? "Only your party leader can queue."
                : "Queue anytime from Hub or open sectors.";
            GUI.Label(new Rect(c1.x + 14f, c1.y + 180f, colW - 28f, 22f), soloHint, NativeFonts.ForText(dimStyle, soloHint));

            // Card B: RANKED 5v5 SQUAD ARENA
            Rect c2 = new Rect(colW + gap, y, colW, row1H);
            GUI.Box(c2, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(c2.x, c2.y, c2.width, 3f), NativeUiTheme.Accent);
            GUI.Label(new Rect(c2.x + 14f, c2.y + 10f, colW - 28f, 22f),
                "2. RANKED 5v5 SQUAD ARENA", NativeFonts.ForText(sectionStyle, "RANKED 5v5"));
            GUI.Label(new Rect(c2.x + 14f, c2.y + 34f, colW - 28f, 18f),
                "TEAM ARENA · BASE STATS · PARTY FRIENDLY · TDM / DOM",
                NativeFonts.ForText(dimStyle, "TEAM ARENA"));

            // Mode Toggle Pills (Any / TDM / Domination)
            float mpW = (colW - 40f) / 3f;
            if (GUI.Button(new Rect(c2.x + 14f, c2.y + 60f, mpW, 30f), "ANY MODE", rankedMode == "any" ? accentBtnStyle : actionBtnStyle))
                rankedMode = "any";
            if (GUI.Button(new Rect(c2.x + 20f + mpW, c2.y + 60f, mpW, 30f), "TDM", rankedMode == "tdm" ? accentBtnStyle : actionBtnStyle))
                rankedMode = "tdm";
            if (GUI.Button(new Rect(c2.x + 26f + mpW * 2f, c2.y + 60f, mpW, 30f), "DOMINATION", rankedMode == "dom" ? accentBtnStyle : actionBtnStyle))
                rankedMode = "dom";

            GUI.Label(new Rect(c2.x + 14f, c2.y + 96f, colW - 28f, 30f),
                "Ranked counts with 2+ humans per team; bots backfill smaller pops so lobbies never stall.",
                NativeFonts.ForText(dimStyle, "Ranked counts"));

            bool queuedTeam = inQueue && m.QueueMode != "solo";
            if (queuedTeam)
            {
                if (GUI.Button(new Rect(c2.x + 14f, c2.y + 132f, colW - 28f, 40f), "CANCEL 5v5 QUEUE", dangerBtnStyle))
                    game.MatchControl("cancel");
            }
            else
            {
                float halfBtn = (colW - 36f) * 0.5f;
                GUI.enabled = inLobby && !inQueue && !follower;
                if (GUI.Button(new Rect(c2.x + 14f, c2.y + 132f, halfBtn, 40f), "QUEUE 5v5 (" + rankedMode.ToUpperInvariant() + ")", accentBtnStyle))
                {
                    game.MatchControl("queue", rankedMode);
                    ShowStatus("Queued for 5v5 " + rankedMode.ToUpperInvariant() + "!");
                }
                GUI.enabled = game.Sector == "hub" && !inQueue && !follower;
                if (GUI.Button(new Rect(c2.x + 22f + halfBtn, c2.y + 132f, halfBtn, 40f), "PRACTICE VS BOTS", actionBtnStyle))
                {
                    game.MatchControl("practice", rankedMode == "dom" ? "dom" : "tdm");
                    ShowStatus("Launching Practice Arena...");
                }
                GUI.enabled = true;
            }
            GUI.Label(new Rect(c2.x + 14f, c2.y + 180f, colW - 28f, 22f),
                game.Sector == "hub" ? "Practice vs Bots launches instantly from The Hub." : "Return to The Hub for Practice vs Bots.",
                NativeFonts.ForText(dimStyle, "Practice"));

            y += row1H + gap;

            // Row 2: Hub duels and the Crucible.
            float row2H = 228f;

            // Card C: HUB DUELS
            Rect c3 = new Rect(0f, y, colW, row2H);
            GUI.Box(c3, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(c3.x, c3.y, c3.width, 3f), NativeUiTheme.Secondary);
            GUI.Label(new Rect(c3.x + 14f, c3.y + 10f, colW - 28f, 22f),
                "3. HUB DUELS  (PRIVATE 1v1)", NativeFonts.ForText(sectionStyle, "HUB DUELS"));
            GUI.Label(new Rect(c3.x + 14f, c3.y + 34f, colW - 28f, 18f),
                "ZERO RISK · FIRST TO 3 KILLS · CHALLENGE ANY PILOT IN HUB",
                NativeFonts.ForText(dimStyle, "ZERO RISK"));

            float dy = c3.y + 58f;
            if (m?.Challenge != null)
            {
                Rect chBox = new Rect(c3.x + 12f, dy, colW - 24f, 64f);
                DrawRect(chBox, NativeUiTheme.SurfaceSelected);
                DrawBorder(chBox, NativeUiTheme.Accent, 1f);
                string who = m.Challenge.Incoming
                    ? "INCOMING DUEL from " + (string.IsNullOrEmpty(m.Challenge.From) ? "a pilot" : m.Challenge.From)
                    : "Challenge sent to " + (string.IsNullOrEmpty(m.Challenge.To) ? "a pilot" : m.Challenge.To) + " — waiting...";
                GUI.Label(new Rect(chBox.x + 10f, chBox.y + 6f, chBox.width - 20f, 20f), who, NativeFonts.ForText(titleStyle, who));
                if (m.Challenge.Incoming)
                {
                    if (GUI.Button(new Rect(chBox.x + 10f, chBox.y + 30f, 110f, 26f), "ACCEPT DUEL", accentBtnStyle))
                        game.MatchControl("duelaccept");
                    if (GUI.Button(new Rect(chBox.x + 128f, chBox.y + 30f, 100f, 26f), "DECLINE", dangerBtnStyle))
                        game.MatchControl("duelcancel");
                }
                else
                {
                    if (GUI.Button(new Rect(chBox.x + 10f, chBox.y + 30f, 130f, 26f), "CANCEL CHALLENGE", dangerBtnStyle))
                        game.MatchControl("duelcancel");
                }
                dy += 70f;
            }

            if (game.Sector != "hub")
            {
                GUI.Label(new Rect(c3.x + 14f, dy + 6f, colW - 28f, 40f),
                    "Fly to The Hub to see live pilots and send instant 1v1 duel challenges.",
                    NativeFonts.ForText(dimStyle, "Fly to Hub"));
            }
            else
            {
                var pilots = game.Social != null ? game.Social.HubPilots : null;
                if (pilots == null || pilots.Count == 0)
                {
                    GUI.Label(new Rect(c3.x + 14f, dy + 6f, colW - 28f, 40f),
                        "No other pilots currently free in The Hub.", NativeFonts.ForText(dimStyle, "No other pilots"));
                }
                else
                {
                    int shown = 0;
                    for (int i = 0; i < pilots.Count && shown < 4 && dy + 30f <= c3.yMax - 8f; i++)
                    {
                        var hp = pilots[i];
                        Rect pr = new Rect(c3.x + 12f, dy, colW - 24f, 30f);
                        DrawRect(pr, i % 2 == 0 ? NativeUiTheme.SurfaceMid : NativeUiTheme.Surface);
                        GUI.Label(new Rect(pr.x + 8f, pr.y + 5f, pr.width - 110f, 20f),
                            hp.Name + (hp.Available ? "" : " (busy)"), NativeFonts.ForText(bodyStyle, hp.Name));
                        GUI.enabled = hp.Available && m?.Challenge == null && !inQueue;
                        if (GUI.Button(new Rect(pr.xMax - 96f, pr.y + 3f, 90f, 24f), "CHALLENGE", actionBtnStyle))
                        {
                            game.MatchControl("duelchallenge", null, hp.Id);
                            ShowStatus("Challenged " + hp.Name + " to a Hub Duel!");
                        }
                        GUI.enabled = true;
                        dy += 33f;
                        shown++;
                    }
                }
            }

            // The Crucible is the PvP sector. Keep the Black Rim rules visible for returning pilots.
            Rect c4 = new Rect(colW + gap, y, colW, row2H);
            GUI.Box(c4, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.Fill(new Rect(c4.x, c4.y, c4.width * 0.5f, 3f), SolarisCyan);
            NativeMenuSkin.Fill(new Rect(c4.center.x, c4.y, c4.width * 0.5f, 3f), ObsidianMagenta);
            GUI.Label(new Rect(c4.x + 14f, c4.y + 10f, colW - 28f, 22f),
                "4. THE CRUCIBLE", NativeFonts.ForText(sectionStyle, "THE CRUCIBLE"));
            GUI.Label(new Rect(c4.x + 14f, c4.y + 34f, colW - 28f, 18f),
                "WARFRONT · TEAM PVP · SOLARIS VS OBSIDIAN",
                NativeFonts.ForText(dimStyle, "WARFRONT"));
            GUI.Label(new Rect(c4.x + 14f, c4.y + 58f, colW - 28f, 44f),
                "Capture keeps, supply depots and the Central Spire. Select The Crucible on the Star Map to deploy.",
                NativeFonts.ForText(bodyStyle, "Capture keeps"));

            var buff = game.BioState?["buff"] as JObject;
            string prepLine = buff != null && !string.IsNullOrEmpty((string)buff["name"])
                ? "Active Ration: " + (string)buff["name"] + " (" + (string)buff["label"] + ")"
                : "Stock rations and tactical cells [7]–[0] in the Bio-Lab.";
            GUI.Label(new Rect(c4.x + 14f, c4.y + 108f, colW - 28f, 34f),
                prepLine, NativeFonts.ForText(dimStyle, prepLine));

            float b4w = (colW - 36f) * 0.5f;
            if (GUI.Button(new Rect(c4.x + 14f, c4.y + 152f, b4w, 34f), "VIEW WARFRONT", accentBtnStyle))
                SelectTab(game, MainTab.Warfront);
            if (GUI.Button(new Rect(c4.x + 22f + b4w, c4.y + 152f, b4w, 34f), "OPEN STAR MAP [M]", actionBtnStyle))
            {
                Close();
                App?.ToggleStarMapFromDock();
            }
            GUI.Label(new Rect(c4.x + 14f, c4.y + 194f, colW - 28f, 20f),
                "Black Rim · Lv 50–60 PvE · Cargo kept on death",
                NativeFonts.ForText(dimStyle, "Black Rim"));

            y += row2H + gap;

            // ── 3. Quick PvP Loadout & Consumables Readiness Footer ──
            Rect foot = new Rect(0f, y, w, 96f);
            GUI.Box(foot, GUIContent.none, NativeMenuSkin.RoundedCard);
            NativeMenuSkin.DrawSectionHeader(new Rect(12f, y + 8f, w - 24f, 20f), "TACTICAL CELLS  ·  WARFRONT & PVE");
            if (GUI.Button(new Rect(w - 138f, y + 5f, 124f, 24f), "BIO-LAB", actionBtnStyle))
                SelectTab(game, MainTab.Cooking);
            float cw = (w - 46f) / 4f;
            for (int i = 0; i < BioTacticalRecipes.Length; i++)
            {
                var r = BioTacticalRecipes[i];
                int st = BioStock(game, r.Id);
                Rect cell = new Rect(14f + i * (cw + 6f), y + 34f, cw, 50f);
                DrawRect(cell, st > 0 ? NativeUiTheme.SurfaceHi : NativeUiTheme.Surface);
                DrawBorder(cell, st > 0 ? NativeUiTheme.Secondary : NativeUiTheme.BorderSubtle, 1f);
                GUI.Label(new Rect(cell.x + 8f, cell.y + 5f, cell.width - 16f, 20f),
                    "[" + r.Hotkey + "] " + r.Name, NativeFonts.ForText(titleStyle, r.Name));
                GUI.Label(new Rect(cell.x + 8f, cell.y + 26f, cell.width - 16f, 18f),
                    r.Badge + "   ·   Stock: " + st, NativeFonts.ForText(dimStyle, r.Badge));
            }

            GUI.EndScrollView();
        }
    }
}
