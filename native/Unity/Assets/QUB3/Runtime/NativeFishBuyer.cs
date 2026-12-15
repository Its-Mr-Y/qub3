using System;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // A read-only Station/Vault companion. Host exclusively owns accepted dock/session facts,
    // authority, GUI navigation and Game.Service; this component never edits the vault/flog.
    public sealed class NativeFishBuyer
    {
        FishBuyerPresentation projection;
        object sessionIdentity;
        int generation = -1, revision = -1, issuedRevision = -1;
        bool open, issued, pending, unknownResult, docked, connected, correlation;
        Vector2 scroll;
        int selected, themeRevision = -1;
        GUIStyle text, heading, small, button, rarity, skinButtonBase;
        static readonly Color DefaultInk = new Color(243 / 255f, 236 / 255f, 255 / 255f, 1f);
        static readonly Color BodyInk = new Color(207 / 255f, 194 / 255f, 232 / 255f, 1f);
        static readonly Color TitleInk = new Color(250 / 255f, 245 / 255f, 255 / 255f, 1f);
        static readonly Color SmallInk = new Color(167 / 255f, 150 / 255f, 201 / 255f, 1f);
        static readonly Type ThemeType = typeof(NativeFishBuyer).Assembly.GetType("Qub3.UnityClient.NativeUiTheme");
        static readonly PropertyInfo ThemeRevisionProp = ThemeType?.GetProperty("Revision", BindingFlags.Public | BindingFlags.Static);
        static readonly PropertyInfo ThemeInkProp = ThemeType?.GetProperty("Ink", BindingFlags.Public | BindingFlags.Static);
        static readonly PropertyInfo ThemeInkBrightProp = ThemeType?.GetProperty("InkBright", BindingFlags.Public | BindingFlags.Static);
        static readonly PropertyInfo ThemeInkDimProp = ThemeType?.GetProperty("InkDim", BindingFlags.Public | BindingFlags.Static);
        static readonly MethodInfo ThemeRemapMethod = ThemeType?.GetMethod(
            "RemapLegacy", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string), typeof(Color) }, null);
        static readonly Func<GUIStyle, string, GUIStyle> ForTextLookup = ResolveForText();
        public bool Open => open;
        public bool Issued => issued;
        public string Error { get; private set; } = "";

        public void Show() { open = true; selected = 0; scroll = Vector2.zero; }
        public void Close() { open = false; selected = 0; scroll = Vector2.zero; }
        public void Retire()
        {
            Close(); revision = -1; projection = null;
            // Do not release an ambiguous sell merely because the station closed/undocked.
            // The same session may return without an identifiable service response.
            pending = unknownResult = docked = connected = false;
            Error = "";
        }
        // Reproject only accepted Station.Revision changes. On an admitting correlated session,
        // release the sell latch once the command completes and Revision (or error) settles;
        // on an uncorrelated session, hold the latch until a new session generation.
        public void Bind(JObject catalog, JObject acceptedProfile, int acceptedRevision,
            object currentSession, int currentGeneration, bool isDocked, bool isConnected,
            bool requestPending, bool unknown, bool correlationAdmitted = false, bool commandError = false)
        {
            if (!isDocked || !isConnected || currentSession == null || currentGeneration < 0)
            { Retire(); return; }
            if (!ReferenceEquals(sessionIdentity, currentSession) || generation != currentGeneration)
            {
                projection = null; issued = false; issuedRevision = -1; revision = -1;
                sessionIdentity = currentSession; generation = currentGeneration;
            }
            docked = isDocked; connected = isConnected;
            pending = requestPending; unknownResult = unknown;
            correlation = correlationAdmitted;
            if (issued && correlationAdmitted && !requestPending && !unknown
                && ((issuedRevision >= 0 && acceptedRevision != issuedRevision) || commandError))
            {
                issued = false;
                issuedRevision = -1;
            }
            if (projection != null && revision == acceptedRevision) return;
            revision = acceptedRevision; projection = null;
            try
            {
                projection = FishBuyerPresentation.FromAccepted(catalog, acceptedProfile,
                    acceptedRevision, currentSession, currentGeneration);
                Error = "";
            }
            catch (FormatException) { Error = "Fish buyer unavailable. Reconnect to refresh."; }
        }
        public bool CanSell => projection != null && projection.CanRequest(revision, sessionIdentity,
            generation, docked, connected, pending, unknownResult, issued);
        // Revalidate the exact live host scope immediately before Game.Service. A rejected request
        // is not retried here. After a successful enqueue, hold all sell actions until reconnect.
        public bool TrySell(string key, bool allOfSpecies, object liveSession, int liveGeneration,
            int liveRevision, bool liveDocked, bool liveConnected, bool livePending,
            bool liveUnknown, Func<JObject, bool> send)
        {
            if (send == null || projection == null ||
                !projection.CanRequest(liveRevision, liveSession, liveGeneration,
                    liveDocked, liveConnected, livePending, liveUnknown, issued)) return false;
            JObject request = projection.Request(key, allOfSpecies);
            if (request == null || !send(request)) return false;
            issued = true;
            issuedRevision = liveRevision;
            return true;
        }
        // Exclusive board navigation: Back, Sell1/All for each row, then global SellAll.
        // Host handles real pad ownership and physical-release gating before invoking it.
        public void Navigate(int delta, bool activate, bool back,
            object liveSession, int liveGeneration, int liveRevision, bool liveDocked,
            bool liveConnected, bool livePending, bool liveUnknown, Func<JObject, bool> send)
        {
            if (!open) return;
            if (back) { Close(); return; }
            int rows = projection?.Rows.Count ?? 0;
            int choices = rows * 2 + 2;
            if (delta != 0) selected = (selected + (delta > 0 ? 1 : choices - 1)) % choices;
            if (!activate) return;
            // The selected Back row is a navigation action, even with an issued sale.
            // Close deliberately preserves that same-session unknown-result latch.
            if (selected == 0) { Close(); return; }
            if (rows == 0) return;
            if (selected == choices - 1)
                TrySell("all", true, liveSession, liveGeneration, liveRevision,
                    liveDocked, liveConnected, livePending, liveUnknown, send);
            else
            {
                var row = projection.Rows[(selected - 1) / 2];
                TrySell(row.Key, (selected - 1) % 2 == 1, liveSession, liveGeneration,
                    liveRevision, liveDocked, liveConnected, livePending, liveUnknown, send);
            }
        }
        static Func<GUIStyle, string, GUIStyle> ResolveForText()
        {
            MethodInfo method = typeof(NativeFonts).GetMethod(
                "ForText",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(GUIStyle), typeof(string) },
                null
            );
            if (method == null)
                return (style, _) => style;
            return (Func<GUIStyle, string, GUIStyle>)Delegate.CreateDelegate(
                typeof(Func<GUIStyle, string, GUIStyle>), method);
        }
        static GUIStyle ResolveSkinButton()
        {
            Type skinType = typeof(NativeFishBuyer).Assembly.GetType("Qub3.UnityClient.NativeMenuSkin");
            MethodInfo buttonMethod = skinType?.GetMethod(
                "Button",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                null,
                new[] { typeof(bool) },
                null
            );
            return buttonMethod?.Invoke(null, new object[] { false }) as GUIStyle;
        }
        static int CurrentThemeRevision() =>
            ThemeRevisionProp != null ? (int)ThemeRevisionProp.GetValue(null) : 1;

        static Color ThemeColor(PropertyInfo prop, Color fallback) =>
            prop != null ? (Color)prop.GetValue(null) : fallback;

        static Color RemapThemeColor(string raw, Color fallback)
        {
            if (ThemeRemapMethod != null)
                return (Color)ThemeRemapMethod.Invoke(null, new object[] { raw, fallback });
            string hex = raw == "#93a1ad" ? "#a796c9" : raw == "#d9e4ea" ? "#f3ecff" : raw;
            return !string.IsNullOrEmpty(hex) && ColorUtility.TryParseHtmlString(hex, out var c) ? c : fallback;
        }

        void Styles()
        {
            int rev = CurrentThemeRevision();
            bool themeChanged = themeRevision != rev;
            if (text == null || themeChanged)
            {
                Color ink = ThemeColor(ThemeInkProp, DefaultInk);
                Color titleInk = ThemeColor(ThemeInkBrightProp, TitleInk);
                Color smallInk = ThemeColor(ThemeInkDimProp, SmallInk);
                Color bodyInk = ThemeType != null ? Color.Lerp(smallInk, ink, 0.53f) : BodyInk;
                text = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = false }, NativeFonts.Face.ChakraRegular);
                text.normal.textColor = bodyInk;
                heading = NativeFonts.Apply(new GUIStyle(text) { fontSize = 20 }, NativeFonts.Face.OxaniumExtraBold);
                heading.normal.textColor = titleInk;
                small = NativeFonts.Apply(new GUIStyle(text) { fontSize = 13 }, NativeFonts.Face.ChakraRegular);
                small.normal.textColor = smallInk;
                rarity = new GUIStyle(text);
            }
            if (button == null || themeChanged || (skinButtonBase != null && button.normal.background == null))
            {
                skinButtonBase = ResolveSkinButton();
                button = NativeFonts.Apply(new GUIStyle(skinButtonBase ?? GUI.skin.button) { fontSize = 15, fixedHeight = 34 }, NativeFonts.Face.ChakraSemiBold);
            }
            themeRevision = rev;
        }
        // Host supplies live accepted facts and its existing Game.Service sender for every click;
        // no direct HTTP, source inventory mutation or optimistic credit update.
        public void Draw(object liveSession, int liveGeneration, int liveRevision,
            bool liveDocked, bool liveConnected, bool livePending, bool liveUnknown,
            Func<JObject, bool> send)
        {
            if (!open) return;
            Styles();
            GUILayout.Label("SELL YOUR CATCH", heading);
            GUILayout.Label(FishBuyerPresentation.Intro, text);
            string backLabel = (selected == 0 ? "> " : "") + "← BACK TO VAULT";
            if (GUILayout.Button(backLabel, ForTextLookup(button, backLabel))) { Close(); return; }
            if (projection == null) { GUILayout.Label(Error, small); return; }
            string shareLine = FishBuyerPresentation.Share + " · " + projection.Credits + " credits";
            GUILayout.Label(shareLine, ForTextLookup(text, shareLine));
            if (issued && (!correlation || unknownResult))
                GUILayout.Label("Sale submitted. Reconnect before another sale.", small);
            else if (issued || unknownResult || pending)
            {
                const string waitLine = "Please wait…";
                GUILayout.Label(waitLine, ForTextLookup(small, waitLine));
            }
            if (projection.Rows.Count == 0) { GUILayout.Label(FishBuyerPresentation.Empty, text); return; }
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(330));
            foreach (var row in projection.Rows)
            {
                GUILayout.BeginHorizontal();
                Color ink = ThemeColor(ThemeInkProp, DefaultInk);
                rarity.normal.textColor = RemapThemeColor(row.Color, ink);
                string rowTitle = row.Name + " · " + row.Rarity;
                GUIStyle rowStyle = ForTextLookup(rarity, rowTitle);
                if (rowStyle != rarity)
                {
                    rowStyle.fontSize = rarity.fontSize;
                    rowStyle.normal.textColor = rarity.normal.textColor;
                }
                GUILayout.Label(rowTitle, rowStyle, GUILayout.MinWidth(150));
                string countLine = "×" + row.Count + " · " + row.UnitPrice + " cr each";
                GUILayout.Label(countLine, ForTextLookup(text, countLine), GUILayout.Width(170));
                bool enabled = GUI.enabled; GUI.enabled = enabled && CanSell;
                if (GUILayout.Button((selected == 1 + 2 * projection.Rows.IndexOf(row) ? "> " : "") + row.OneLabel, button, GUILayout.Width(78)))
                    TrySell(row.Key, false, liveSession, liveGeneration, liveRevision,
                        liveDocked, liveConnected, livePending, liveUnknown, send);
                if (GUILayout.Button((selected == 2 + 2 * projection.Rows.IndexOf(row) ? "> " : "") + row.AllLabel, button, GUILayout.Width(142)))
                    TrySell(row.Key, true, liveSession, liveGeneration, liveRevision,
                        liveDocked, liveConnected, livePending, liveUnknown, send);
                GUI.enabled = enabled;
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            string totalLine = "Everything · " + projection.TotalText;
            GUILayout.Label(totalLine, ForTextLookup(heading, totalLine), GUILayout.MinWidth(180));
            bool prior = GUI.enabled; GUI.enabled = prior && CanSell;
            if (GUILayout.Button((selected == 1 + projection.Rows.Count * 2 ? "> " : "") + "SELL ALL FISH", button, GUILayout.Width(160)))
                TrySell("all", true, liveSession, liveGeneration, liveRevision,
                    liveDocked, liveConnected, livePending, liveUnknown, send);
            GUI.enabled = prior;
            GUILayout.EndHorizontal();
            GUILayout.EndScrollView();
        }
    }
}
