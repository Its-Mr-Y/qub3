using System;
using System.Globalization;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Standalone human board: NativeApp owns overlay input, origin/session binding and Back.
    // The model never ranks locally, grants rewards, persists data or touches the game socket.
    public sealed class NativeHumanLeaderboards : IDisposable
    {
        readonly HumanLeaderboardClient client = new HumanLeaderboardClient();
        string kind = "team";
        double nextRefresh;
        Vector2 tabScroll, rowScroll;
        bool revealTab;
        GUIStyle boardTitle, text, head, headRight, cellRight, mine, mineRight, mineRow, tier;
        static Texture2D mineTexture;
        static int mineThemeRevision = -1;
        int themeRevision = -1;
        HumanLeaderboardClient.View frameState;
        string frameKind = "team";
        bool frameCached;
        public bool Opened => client.Current.Open;
        public HumanLeaderboardClient.View Current => client.Current;
        public string Kind => kind;

        // Call only with the current approved game endpoint and active Session identity.
        public void Open(Uri origin, string publicPid, object session, int generation, double nowSeconds)
        {
            client.Bind(origin, publicPid, session, generation);
            client.Open();
            kind = "team"; rowScroll = tabScroll = Vector2.zero; revealTab = false;
            frameCached = false;
            nextRefresh = nowSeconds + 15;
            _ = client.RefreshAsync();
        }
        public void Close()
        {
            client.Close();
            frameCached = false;
            revealTab = false;
        }
        public void Dispose() => client.Dispose();
        public void Tick(Uri origin, string publicPid, object session, int generation,
            bool connected, double nowSeconds)
        {
            if (!Opened) return;
            if (!connected) { Close(); return; }
            // Binding a new session/origin clears the old snapshot and cancels its reply.
            bool changed = client.Bind(origin, publicPid, session, generation);
            if (changed || nowSeconds >= nextRefresh)
            {
                nextRefresh = nowSeconds + 15;
                _ = client.RefreshAsync();
            }
        }
        public void Choose(string next)
        {
            int i = HumanLeaderboardSnapshot.Index(next);
            if (HumanLeaderboardSnapshot.Kinds[i] == next && kind != next) { kind = next; rowScroll = Vector2.zero; }
        }
        // Host supplies non-consumed keyboard/pad edges while this panel exclusively owns input.
        public void Navigate(bool left, bool right, bool back)
        {
            if (!Opened) return;
            if (back) { Close(); return; }
            int i = HumanLeaderboardSnapshot.Index(kind);
            if (left || right)
            {
                Choose(HumanLeaderboardSnapshot.Kinds[(i + (right ? 1 : 8)) % 9]);
                revealTab = true;
            }
        }
        static string Note(HumanLeaderboardClient.View view, string kind, int rows)
        {
            if (view.Failed) return view.Snapshot != null
                ? "Showing the last update. Refresh failed; retrying automatically."
                : "Could not load leaderboards. Retrying automatically.";
            if (view.Snapshot == null) return "Loading leaderboards…";
            return "Players only · " + (rows == 300 ? "Top 300" : rows + " ranked") + " · "
                + view.Snapshot.Online + " online. " + (kind == "team"
                    ? "Ranked by team arena rating. Complete a ranked match to appear."
                    : kind == "solo" ? "Ranked by 1v1 rating. Complete a ranked 1v1 against another player to appear."
                    : "Ranked by total XP. Earn XP in this skill to appear.");
        }
        // Row/cell tokens from live public/_head.html: #ladder td (padding 8px, 15px), th (13px, dim,
        // padding 6px 8px), td.n/th.n Oxanium right-aligned, tr.me td background #0f2726, row rule #18202a.
        static Color Backdrop => NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .72f);
        static Color MineRow => NativeUiTheme.SurfaceSelected;
        static Color RowRule => NativeUiTheme.BorderSubtle;
        void Styles()
        {
            if (mineTexture == null || mineThemeRevision != NativeUiTheme.Revision)
            {
                mineThemeRevision = NativeUiTheme.Revision;
                if (mineTexture != null) UnityEngine.Object.Destroy(mineTexture);
                mineTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                mineTexture.SetPixel(0, 0, MineRow); mineTexture.Apply();
                if (mineRow != null) mineRow.normal.background = mineTexture;
            }
            if (text != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            boardTitle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 34, richText = false, wordWrap = true,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            boardTitle.normal.textColor = NativeUiTheme.InkBright;
            text = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, richText = false, wordWrap = false, padding = new RectOffset(8, 8, 8, 8)
            }, NativeFonts.Face.ChakraRegular);
            text.normal.textColor = NativeUiTheme.Ink;
            head = NativeFonts.Apply(new GUIStyle(text) { fontSize = 13, padding = new RectOffset(8, 8, 6, 6) },
                NativeFonts.Face.ChakraMedium);
            head.normal.textColor = NativeUiTheme.InkDim;
            headRight = NativeFonts.Apply(new GUIStyle(head) { alignment = TextAnchor.MiddleRight },
                NativeFonts.Face.OxaniumSemiBold);
            cellRight = NativeFonts.Apply(new GUIStyle(text) { alignment = TextAnchor.MiddleRight },
                NativeFonts.Face.OxaniumSemiBold);
            mine = new GUIStyle(text); mine.normal.textColor = NativeUiTheme.Secondary;
            mineRight = NativeFonts.Apply(new GUIStyle(mine) { alignment = TextAnchor.MiddleRight },
                NativeFonts.Face.OxaniumSemiBold);
            mineRow = new GUIStyle(); mineRow.normal.background = mineTexture;
            // White base so GUI.color tints tier labels without mutating a shared/cached GUIStyle.
            tier = new GUIStyle(text);
            tier.normal.textColor = Color.white;
        }
        public void Draw()
        {
            if (Event.current.type == EventType.Layout || !frameCached)
            {
                frameState = client.Current;
                frameKind = kind;
                frameCached = true;
            }
            if (!frameState.Open) return;
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try { DrawPanel(frameState, frameKind); }
            finally { GUI.skin = priorSkin; }
        }
        static void Rule(Color color, float height = 1f) =>
            NativeMenuSkin.Fill(GUILayoutUtility.GetRect(1, height, GUILayout.ExpandWidth(true)), color);
        void DrawPanel(HumanLeaderboardClient.View state, string activeKind)
        {
            Styles();
            int index = HumanLeaderboardSnapshot.Index(activeKind);
            bool skill = index > 1;
            var rows = state.Snapshot?.Rows(activeKind);
            // Live #board: backdrop tint + .deckpanel width min(900px,100%), 24px margin top and bottom, centred.
            NativeMenuSkin.Fill(new Rect(0, 0, Screen.width, Screen.height), Backdrop);
            float width = Mathf.Min(900, Mathf.Max(300, Screen.width - 32));
            float height = Mathf.Max(200, Screen.height - 48);
            var panel = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            NativeMenuSkin.Panel(panel);
            // Inner content: 28px side padding, 3px accent edge already drawn by Panel.
            GUILayout.BeginArea(new Rect(panel.x + 28, panel.y + 3, panel.width - 56, panel.height - 27), GUIStyle.none);
            GUILayout.Space(24);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            GUILayout.Label("QUB3 / HUMAN PILOTS", NativeMenuSkin.Eyebrow);
            string heading = (HumanLeaderboardSnapshot.Labels[index] + " leaderboard").ToUpperInvariant();
            GUILayout.Label(heading, NativeFonts.ForText(boardTitle, heading));
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            var backStyle = NativeMenuSkin.Button(false);
            const string backText = "← Flight deck";
            if (GUILayout.Button(backText, NativeFonts.ForText(backStyle, backText), GUILayout.Width(175))) Close();
            GUILayout.EndHorizontal();
            GUILayout.Space(16);
            Rule(NativeUiTheme.Border);
            tabScroll = GUILayout.BeginScrollView(tabScroll, false, false,
                NativeMenuSkin.Skin.horizontalScrollbar, GUIStyle.none, GUILayout.Height(58));
            GUILayout.BeginHorizontal();
            Rect selectedTabRect = default;
            bool hasSelectedTabRect = false;
            for (int i = 0; i < HumanLeaderboardSnapshot.Kinds.Count; i++)
            {
                // Selected tab uses the accent-bordered art (live .opt[aria-pressed=true]).
                string tabText = (index == i ? "● " : "") + HumanLeaderboardSnapshot.Labels[i];
                var tabStyle = NativeMenuSkin.Button(index == i);
                if (GUILayout.Button(tabText, NativeFonts.ForText(tabStyle, tabText),
                    GUILayout.Width(i < 2 ? 142 : 125))) Choose(HumanLeaderboardSnapshot.Kinds[i]);
                if (index == i && Event.current.type == EventType.Repaint)
                {
                    selectedTabRect = GUILayoutUtility.GetLastRect();
                    hasSelectedTabRect = true;
                }
            }
            GUILayout.EndHorizontal(); GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                float tabViewport = GUILayoutUtility.GetLastRect().width;
                if (revealTab && hasSelectedTabRect && tabViewport > 16f)
                {
                    if (selectedTabRect.xMin < tabScroll.x)
                        tabScroll.x = Mathf.Max(0f, selectedTabRect.xMin);
                    else if (selectedTabRect.xMax > tabScroll.x + tabViewport)
                        tabScroll.x = Mathf.Max(0f, selectedTabRect.xMax - tabViewport);
                }
                revealTab = false;
            }
            string note = Note(state, activeKind, rows?.Count ?? 0);
            GUILayout.Label(note, NativeFonts.ForText(NativeMenuSkin.Note, note));
            rowScroll = GUILayout.BeginScrollView(rowScroll);
            GUILayout.BeginHorizontal();
            GUILayout.Label("#", headRight, GUILayout.Width(44));
            GUILayout.Label("Pilot", head, GUILayout.MinWidth(130));
            if (skill)
            {
                GUILayout.Label("Level", headRight, GUILayout.Width(88));
                GUILayout.Label("XP", headRight, GUILayout.Width(120));
            }
            else
            {
                GUILayout.Label("Tier", head, GUILayout.Width(105));
                GUILayout.Label("Rating", headRight, GUILayout.Width(85));
                string recHead = activeKind == "solo" ? "W–L–D" : "W–L";
                GUILayout.Label(recHead, NativeFonts.ForText(headRight, recHead), GUILayout.Width(105));
                GUILayout.Label("K/D", headRight, GUILayout.Width(75));
            }
            GUILayout.EndHorizontal();
            Rule(RowRule);
            if (rows == null || rows.Count == 0)
            {
                string emptyMsg = rows == null
                    ? (state.Failed ? "Leaderboards are unavailable." : "Loading leaderboards…")
                    : skill ? "No pilots have earned XP in this skill yet." : "No pilots have completed a ranked match yet.";
                GUILayout.Label(emptyMsg, NativeFonts.ForText(NativeMenuSkin.Note, emptyMsg));
            }
            if (rows != null)
            {
                Color priorColor = GUI.color;
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i]; bool own = row.Pid == state.PublicPid;
                    var style = own ? mine : text;
                    var right = own ? mineRight : cellRight;
                    string rankText = (i + 1).ToString(CultureInfo.InvariantCulture);
                    string pilotText = row.Name + (own ? "  You" : "");
                    GUILayout.BeginHorizontal(own ? mineRow : GUIStyle.none);
                    GUILayout.Label(rankText, right, GUILayout.Width(44));
                    GUILayout.Label(pilotText, NativeFonts.ForText(style, pilotText), GUILayout.MinWidth(130));
                    if (skill)
                    {
                        string levelText = row.Level.ToString(CultureInfo.InvariantCulture);
                        string xpText = row.XpText;
                        GUILayout.Label(levelText, right, GUILayout.Width(88));
                        GUILayout.Label(xpText, NativeFonts.ForText(right, xpText), GUILayout.Width(120));
                    }
                    else
                    {
                        Color color = NativeUiTheme.RemapLegacy(HumanLeaderboardSnapshot.TierColor(row.Rating), NativeUiTheme.Ink);
                        GUI.color = color * priorColor;
                        GUILayout.Label(row.Tier, NativeFonts.ForText(tier, row.Tier), GUILayout.Width(105));
                        GUI.color = priorColor;
                        string ratingText = row.RatingText;
                        string recordText = row.Record(activeKind == "solo");
                        string kdText = row.KillDeath;
                        GUILayout.Label(ratingText, right, GUILayout.Width(85));
                        GUILayout.Label(recordText, NativeFonts.ForText(right, recordText), GUILayout.Width(105));
                        GUILayout.Label(kdText, right, GUILayout.Width(75));
                    }
                    GUILayout.EndHorizontal();
                    Rule(RowRule);
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
