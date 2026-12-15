using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // Browser renderLoadout (two wing tables side by side, stacked under 700 px, enemy firepower,
    // best counter shield) while the server countdown is above COUNTDOWN, then the #center "Launching"
    // numeral for the last 3 s. A dead pilot who sees a match at countdown <= 3 gets "Joining in
    // progress" for 3 s (browser centerMsg in applyState). Display only: all inputs are accepted facts.
    public sealed class NativeMatchLoadout
    {
        const float JoinSeconds = 3f;
        const float StackBelowWidth = 700f;
        const float ShipWidth = 84f, WeaponWidth = 150f, ShieldWidth = 84f, WingGap = 16f;

        static Color Backdrop => NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, 0xd8 / 255f);
        static Color PanelFill => NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, .92f);
        static Color Line => NativeUiTheme.Border;
        static Color Accent => NativeUiTheme.Accent;
        static Color RowRule => NativeUiTheme.BorderSubtle;
        static Color MineRow => NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .22f);
        static Color Ink => NativeUiTheme.Ink;
        static Color Dim => NativeUiTheme.InkDim;
        static readonly string[] Dt = { "l", "k", "x" };
        static readonly string[] DtName = { "Laser", "Kinetic", "Explosive" };

        GUIStyle head, timerStyle, colHead, row, note, noteRich, allyHead, enemyHead, weaponRow, mineBg;
        GUIStyle centerHead, centerShadow, centerSub;
        static Texture2D mineTexture;
        static int mineThemeRevision = -1;
        int centerFontPx = -1, themeRevision = -1, centerThemeRevision = -1;
        Vector2 scroll;
        string joinKey;
        float joinUntil = -1f;
        bool frameLoadout, frameNumeral, frameJoining;
        public bool Visible { get; private set; }

        public void Draw(Game game, JObject catalog)
        {
            Visible = false;
            if (game == null || !game.CompetitiveSupported || !game.Session.Connected || !game.World.Ready) return;
            var m = game.Matches;
            if (!m.InMatch || m.Leaving || m.Finished != null
                || !m.Current(game.Generation, game.WorldEpoch, game.MatchMid)
                || game.Generation != game.Session.Generation) return;
            if (Event.current.type == EventType.Layout || (!frameLoadout && !frameNumeral && !frameJoining))
            {
                frameLoadout = MatchLoadoutPreview.LoadoutPhase(m.Countdown);
                frameNumeral = MatchLoadoutPreview.NumeralPhase(m.Countdown);
                frameJoining = !game.LocalAlive && m.Countdown <= MatchLoadoutPreview.CountdownBoundary && JoinShowing(game);
            }
            bool loadout = frameLoadout, numeral = frameNumeral, joining = frameJoining;
            if (!loadout && !numeral)
            {
                if (joining) { EnsureCenterStyles(); DrawCenter("Joining in progress", null); }
                return;
            }
            EnsureStyles();
            Visible = true;
            int depth = GUI.depth;
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                GUI.depth = -105;
                if (numeral)
                {
                    EnsureCenterStyles();
                    DrawCenter(m.Countdown.ToString(CultureInfo.InvariantCulture), "Launching");
                    if (joining) DrawCenter("Joining in progress", null, 72f);
                    return;
                }

                // .overlay + #loadout .panel: width min(980px, 100%), padding 24px, centred.
                NativeMenuSkin.Fill(new Rect(0, 0, Screen.width, Screen.height), Backdrop);
                float width = Mathf.Min(980, Mathf.Max(240, Screen.width - 32));
                float height = Mathf.Min(560, Mathf.Max(200, Screen.height - 32));
                var bounds = new Rect((Screen.width - width) * .5f, (Screen.height - height) * .5f, width, height);
                DrawPanel(bounds);

                float pad = width < 480 ? 16f : 24f;
                float inner = width - pad * 2f;
                GUILayout.BeginArea(new Rect(bounds.x + pad, bounds.y + pad, inner, height - pad * 2f), GUIStyle.none);

                // .bhead: title left (h2 30px) + #lotm right (num 22px).
                string title = MatchLoadoutPreview.Title(m);
                string launch = MatchLoadoutPreview.LaunchLine(m.Countdown);
                GUILayout.BeginHorizontal();
                GUILayout.Label(title, NativeFonts.ForText(head, title));
                GUILayout.FlexibleSpace();
                GUILayout.Label(launch, NativeFonts.ForText(timerStyle, launch));
                GUILayout.EndHorizontal();
                GUILayout.Space(12);

                scroll = GUILayout.BeginScrollView(scroll);
                var enemy = new List<JObject>();
                bool side = Screen.width >= StackBelowWidth;
                float contentWidth = inner - 20f;
                float column = side ? (contentWidth - WingGap) / 2f : contentWidth;
                if (side) GUILayout.BeginHorizontal();
                for (int i = 0; i < 2; i++)
                {
                    int team = i == 0 ? m.Team : 1 - m.Team;
                    if (i == 1) GUILayout.Space(side ? WingGap : 12);
                    DrawWing(game, catalog, team, m.Team, column, enemy);
                }
                if (side) GUILayout.EndHorizontal();
                GUILayout.Space(14);

                var owned = game.Station.GuideProfile?["owned"]?["shd"];
                string firepower = FormatFirepower(MatchLoadoutPreview.Mix(enemy, catalog), catalog, owned);
                GUILayout.Label(firepower, NativeFonts.ForText(noteRich, firepower));
                GUILayout.Space(6);
                const string footer = "Dock at the Hub to change your hull and weapons in the Hangar.";
                GUILayout.Label(footer, NativeFonts.ForText(note, footer));
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally
            {
                GUI.skin = priorSkin;
                GUI.depth = depth;
            }
        }

        // One wing as a table: Pilot / Ship / Weapons / Shield. Own row uses #0f2726 background.
        void DrawWing(Game game, JObject catalog, int team, int myTeam, float width, List<JObject> enemy)
        {
            GUILayout.BeginVertical(GUILayout.Width(width));
            string heading = team == myTeam ? "Your wing" : "Enemy wing";
            var headingStyle = team == myTeam ? allyHead : enemyHead;
            GUILayout.Label(heading, NativeFonts.ForText(headingStyle, heading));
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Pilot", colHead, GUILayout.ExpandWidth(true));
            GUILayout.Label("Ship", colHead, GUILayout.Width(ShipWidth));
            GUILayout.Label("Weapons", colHead, GUILayout.Width(WeaponWidth));
            GUILayout.Label("Shield", colHead, GUILayout.Width(ShieldWidth));
            GUILayout.EndHorizontal();
            Rule(Line);
            foreach (var ship in game.Ships.Values.Where(s => s.Team == team
                && s.ScopeGeneration == game.Generation && s.ScopeWorldEpoch == game.WorldEpoch
                && s.ScopeMid == game.MatchMid && !string.IsNullOrEmpty(s.Name)).OrderBy(s => s.Id))
            {
                var lo = ship.Loadout;
                if (team != myTeam && lo != null) enemy.Add(lo);
                bool mine = ship.Id == game.You;
                string first = WeaponType(catalog, lo, "wep"), second = WeaponType(catalog, lo, "wep2");
                string pilot = ship.Name + (ship.Human == true ? "" : " [AI]");
                string hull = HullName(catalog, lo);
                string weapons = Rich(first) + " + " + Rich(second);
                string shield = Lookup(catalog, "SHIELDS", lo, "shd", "type") ?? "?";
                GUILayout.BeginHorizontal(mine ? mineBg : GUIStyle.none);
                GUILayout.Label(pilot, NativeFonts.ForText(row, pilot), GUILayout.ExpandWidth(true));
                GUILayout.Label(hull, NativeFonts.ForText(row, hull), GUILayout.Width(ShipWidth));
                GUILayout.Label(weapons, NativeFonts.ForText(weaponRow, weapons), GUILayout.Width(WeaponWidth));
                GUILayout.Label(shield, NativeFonts.ForText(row, shield), GUILayout.Width(ShieldWidth));
                GUILayout.EndHorizontal();
                Rule(RowRule);
            }
            GUILayout.EndVertical();
        }

        // Browser "Joining in progress": shown for 3 s the first time this match is seen dead at countdown <= 3.
        bool JoinShowing(Game game)
        {
            string key = game.Generation + ":" + game.WorldEpoch + ":" + game.MatchMid;
            if (key != joinKey) { joinKey = key; joinUntil = Time.unscaledTime + JoinSeconds; }
            return Time.unscaledTime < joinUntil;
        }

        // Live #center: top 30%, Oxanium ExtraBold 40px, #e9eff1, 2px black shadow; small 16px ChakraSemiBold #93a1ad.
        void DrawCenter(string main, string sub, float extraY = 0f)
        {
            float s = NativeHUD.HudScale;
            if (s <= 0f) return;
            int depth = GUI.depth;
            Color priorColor = GUI.color;
            try
            {
                GUI.depth = -105;
                GUI.color = Color.white;
                float top = Screen.height * .3f + extraY * s;
                float titleH = 48f * s;
                GUI.Label(new Rect(2f * s, top + 2f * s, Screen.width, titleH), main, NativeFonts.ForText(centerShadow, main));
                GUI.Label(new Rect(0, top, Screen.width, titleH), main, NativeFonts.ForText(centerHead, main));
                if (!string.IsNullOrEmpty(sub))
                    GUI.Label(new Rect(0, top + titleH, Screen.width, 24f * s), sub, NativeFonts.ForText(centerSub, sub));
            }
            finally
            {
                GUI.color = priorColor;
                GUI.depth = depth;
            }
        }

        void EnsureCenterStyles()
        {
            float s = NativeHUD.HudScale;
            if (s <= 0f) s = 1f;
            int px = Mathf.RoundToInt(40f * s);
            if (centerHead != null && centerFontPx == px && centerThemeRevision == NativeUiTheme.Revision) return;
            centerThemeRevision = NativeUiTheme.Revision;
            centerFontPx = px;
            centerHead = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = px,
                alignment = TextAnchor.UpperCenter,
                wordWrap = false,
                richText = false,
            }, NativeFonts.Face.OxaniumExtraBold);
            centerHead.normal.textColor = Ink;
            centerShadow = new GUIStyle(centerHead);
            centerShadow.normal.textColor = Color.black;
            centerSub = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(16f * s),
                alignment = TextAnchor.UpperCenter,
                wordWrap = false,
                richText = false,
            }, NativeFonts.Face.ChakraSemiBold);
            centerSub.normal.textColor = Dim;
        }

        void EnsureStyles()
        {
            if (mineTexture == null || mineThemeRevision != NativeUiTheme.Revision)
            {
                mineThemeRevision = NativeUiTheme.Revision;
                if (mineTexture != null) UnityEngine.Object.Destroy(mineTexture);
                mineTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                mineTexture.SetPixel(0, 0, MineRow);
                mineTexture.Apply();
                if (mineBg != null) mineBg.normal.background = mineTexture;
            }
            if (head != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            head = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumExtraBold);
            head.normal.textColor = Ink;

            timerStyle = NativeFonts.Apply(new GUIStyle(head)
            {
                fontSize = 22,
                alignment = TextAnchor.MiddleRight,
                wordWrap = false,
            }, NativeFonts.Face.OxaniumSemiBold);
            timerStyle.normal.textColor = Ink;

            allyHead = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            enemyHead = new GUIStyle(allyHead);
            allyHead.normal.textColor = NativeUiTheme.Secondary;
            enemyHead.normal.textColor = NativeUiTheme.Danger;

            colHead = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(8, 8, 6, 6),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraMedium);
            colHead.normal.textColor = Dim;

            row = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(8, 8, 6, 6),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            row.normal.textColor = Ink;

            weaponRow = new GUIStyle(row) { richText = true };

            note = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            note.normal.textColor = Dim;
            noteRich = new GUIStyle(note) { richText = true };

            mineBg = new GUIStyle();
            mineBg.normal.background = mineTexture;
        }

        static void DrawPanel(Rect r)
        {
            NativeMenuSkin.Fill(r, PanelFill);
            NativeMenuSkin.Fill(new Rect(r.x, r.y, r.width, 2), Accent);
            NativeMenuSkin.Fill(new Rect(r.x, r.yMax - 1, r.width, 1), Line);
            NativeMenuSkin.Fill(new Rect(r.x, r.y + 2, 1, r.height - 3), Line);
            NativeMenuSkin.Fill(new Rect(r.xMax - 1, r.y + 2, 1, r.height - 3), Line);
        }

        static void Rule(Color color) =>
            NativeMenuSkin.Fill(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), color);

        static string FormatFirepower(double[] mix, JObject catalog, JToken ownedShields)
        {
            double tot = mix[0] + mix[1] + mix[2];
            if (tot <= 0) tot = 1;
            var parts = new string[3];
            for (int i = 0; i < 3; i++)
            {
                string pct = Math.Round(mix[i] / tot * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture);
                string hex = NativeUiTheme.Hex(i == 0 ? NativeUiTheme.Secondary : i == 1 ? NativeUiTheme.Gold : NativeUiTheme.Danger);
                parts[i] = "<color=" + hex + ">" + DtName[i] + " " + pct + "%</color>";
            }
            string best = MatchLoadoutPreview.BestShield(mix, catalog);
            string name = (string)catalog?["SHIELDS"]?[best]?["name"] ?? best;
            bool owned = false;
            if (ownedShields is JArray arr) foreach (var s in arr) if ((string)s == best) owned = true;
            return "Enemy firepower: " + string.Join(" · ", parts) + ". Best counter: <color=" + NativeUiTheme.Hex(NativeUiTheme.Ink) + "><b>" + name + "</b></color>"
                + (owned ? "" : " (locked)") + ".";
        }

        static string Lookup(JObject catalog, string group, JObject lo, string key, string field)
        {
            string id = (string)lo?[key];
            if (string.IsNullOrEmpty(id)) return null;
            return (catalog?[group]?[id]?[field] as JValue)?.Value as string;
        }

        static string HullName(JObject catalog, JObject lo)
        {
            string name = Lookup(catalog, "HULLS", lo, "hull", "name");
            return name == null ? "?" : name.Substring(name.LastIndexOf(' ') + 1);
        }

        static string WeaponType(JObject catalog, JObject lo, string key) => Lookup(catalog, "WEAPONS", lo, key, "type");

        static string Rich(string type)
        {
            if (type == null) return "?";
            string hex = type switch
            {
                "Laser" => NativeUiTheme.Hex(NativeUiTheme.Secondary),
                "Kinetic" => NativeUiTheme.Hex(NativeUiTheme.Gold),
                "Explosive" => NativeUiTheme.Hex(NativeUiTheme.Danger),
                _ => NativeUiTheme.Hex(NativeUiTheme.AccentSoft),
            };
            return "<color=" + hex + ">" + type + "</color>";
        }
    }
}
