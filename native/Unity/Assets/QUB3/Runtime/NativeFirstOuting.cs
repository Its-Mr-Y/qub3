using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Separate, read-only guide; completion is owned by the accepted server result.
    public sealed class NativeFirstOuting : MonoBehaviour
    {
        readonly FirstOutingRoute route = new FirstOutingRoute();
        GUIStyle title, body, small, action;
        int themeRevision = -1;
        static Color Panel => NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .92f);
        static Color Accent => NativeUiTheme.Accent;
        void Styles()
        {
            int rev = NativeUiTheme.Revision;
            bool rebuild = themeRevision != rev;
            if (title == null || rebuild)
            {
                if (title == null)
                {
                    title = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true }, NativeFonts.Face.OxaniumSemiBold);
                    body = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true }, NativeFonts.Face.ChakraRegular);
                    small = new GUIStyle(body) { fontSize = 11 };
                }
                title.normal.textColor = NativeUiTheme.InkBright;
                body.normal.textColor = NativeUiTheme.Ink;
                small.normal.textColor = NativeUiTheme.AccentSoft;
            }
            if (action == null || action.normal.background == null || rebuild)
                action = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Button(false)) { fontSize = 13 }, NativeFonts.Face.ChakraSemiBold);
            themeRevision = rev;
        }
        static void Fill(Rect r, Color c)
        {
            var prior = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prior;
        }
        public void DrawFlight(NativeApp app, bool visible)
        {
            if (Event.current.type != EventType.Repaint || app == null) return;
            Game game = app.CurrentGame;
            FirstOutingGuide.Card card = visible && game != null ? FirstOutingGuide.Current(game, app.InputCardHint("thrUp"), app.InputCardHint("boost"), app.InputCardHint("mode")) : null;
            // Accepted fishing and race overlays take precedence over the first-outing card.
            bool fishing = game != null && game.Fishing.Phase.Snapshot != null
                && game.Fishing.Phase.Snapshot.Phase != Qub3.Native.FishingPolicy.FishingPhase.Ended;
            bool shown = game != null && FirstOutingGuide.Visible(card, game.Station.GuideProfile,
                game.Sector, visible && !app.IsOverlayOpen, fishing, game.RaceSupported && game.Race.Running, app.View.Cockpit);
            if (!shown) { route.Reset(); return; }
            Styles();
            float width = Mathf.Min(260, Screen.width * .45f - 18);
            if (width < 155 || Screen.height < 250) return;
            var rect = new Rect(Screen.width < 760 ? 12 : 20, Screen.width < 760 ? 110 : 70,
                width, Mathf.Min(170, Screen.height - (Screen.width < 760 ? 126 : 88)));
            if (rect.height < 75) return;
            Fill(rect, Panel);
            Fill(new Rect(rect.x, rect.y, 2, rect.height), Accent);
            float inner = rect.width - 20;
            GUI.Label(new Rect(rect.x + 10, rect.y + 7, inner, 36), card.Title, NativeFonts.ForText(title, card.Title));
            GUI.Label(new Rect(rect.x + 10, rect.y + 42, inner, rect.height - 48), card.Text, NativeFonts.ForText(body, card.Text));
            var hint = route.Advance(game.World, game.Generation, game.MatchMid, game.WorldEpoch,
                game.Predictor.Spawn, game.Sector, game.LocalAlive, visible && !app.IsOverlayOpen,
                card.Destination, game.Predictor.State.Position);
            if (hint != null && rect.yMax + 30 < Screen.height * .46f)
            {
                var direction = SectorNavigation.Measure(game.Predictor.State.Position, game.Predictor.State.Rotation, hint.Position);
                string label = hint.Label + " · " + hint.Distance + " m";
                string bearing = SectorNavigation.DirectionLabel(direction);
                var nav = new Rect(rect.x, rect.yMax + 5, rect.width, 39);
                Fill(nav, Panel);
                Fill(new Rect(nav.x, nav.y, 2, nav.height), Accent);
                GUI.Label(new Rect(nav.x + 10, nav.y + 2, nav.width - 16, 18), label, NativeFonts.ForText(small, label));
                GUI.Label(new Rect(nav.x + 10, nav.y + 19, nav.width - 16, 17), bearing, NativeFonts.ForText(small, bearing));
            }
        }
        static bool HasTab(Game game) => game != null && game.Playing && game.Station.Supported
            && game.Welcomed && game.Generation == game.Session.Generation
            && game.World.Ready && FirstOutingGuide.From(game.Station.GuideProfile, game.Sector)?.Tab != null;
        static string TabLabel(string tab) => tab == "equip" ? "Equip" : tab == "refine" ? "Refine" : "Craft";
        public bool DrawWorkshopButton(Game game, bool focused, Action openWorkshop)
        {
            if (!HasTab(game)) return false;
            Styles();
            var card = FirstOutingGuide.From(game.Station.GuideProfile, game.Sector);
            string tab = TabLabel(card.Tab);
            if (game.Docked)
            {
                string caption = (focused ? "> " : "") + "WORKSHOP → " + tab;
                if (GUILayout.Button(caption, NativeFonts.ForText(action, caption))) openWorkshop?.Invoke();
            }
            else
            {
                string caption = "Dock at Hub for Workshop → " + tab;
                bool prior = GUI.enabled;
                GUI.enabled = false;
                GUILayout.Button(caption, NativeFonts.ForText(action, caption));
                GUI.enabled = prior;
            }
            return true;
        }
        // Called within NativeApp's existing scroll view, above its unchanged recovery buttons.
        public bool WorkshopAction(Game game) => game != null && game.Docked && game.Station.Supported
            && game.Welcomed && game.Generation == game.Session.Generation
            && game.World.Ready && FirstOutingGuide.From(game.Station.GuideProfile, game.Sector)?.Tab != null;
        public void DrawMenu(Game game, bool connected)
        {
            if (!connected || game == null || !game.Welcomed || game.Fatal) return;
            Styles();
            var profile = game.Station.GuideProfile;
            if (profile == null) return;
            var done = FirstOutingGuide.TutorialDone(profile);
            var named = FirstOutingGuide.Named(profile);
            if (done == false && !game.Playing)
            {
                const string first = "Take your first flight";
                const string info = "Learn to steer, stop and shoot in five short steps. Or explore the safe Hub now.";
                GUILayout.Label(first, NativeFonts.ForText(title, first));
                GUILayout.Label(info, NativeFonts.ForText(body, info));
            }
            else if (done == null)
                GUILayout.Label("Loading…", NativeFonts.ForText(body, "Loading…"));
            else
            {
                var card = game.Playing && game.World.Ready && game.Session.Connected
                    && game.Generation == game.Session.Generation
                    ? FirstOutingGuide.From(profile, game.Sector) : null;
                if (card != null)
                {
                    GUILayout.Label(card.Title, NativeFonts.ForText(title, card.Title));
                    GUILayout.Label(card.Text, NativeFonts.ForText(body, card.Text));
                    if (!game.Docked && game.Station.Supported && card.Tab != null)
                    {
                        string disabledCaption = "Dock at Hub for Workshop → " + TabLabel(card.Tab);
                        bool prior = GUI.enabled;
                        GUI.enabled = false;
                        GUILayout.Button(disabledCaption, NativeFonts.ForText(action, disabledCaption));
                        GUI.enabled = prior;
                    }
                }
                else GUILayout.Label("Loading…", NativeFonts.ForText(body, "Loading…"));
            }
            string lesson = named == false ? "Choose a pilot name above to start flying."
                : game.TutorialSupported ? "Optional safe flight lesson: start or replay from this menu."
                : "Safe flight lesson: playable in the browser; this native session does not admit tutorial matches.";
            GUILayout.Label(lesson, NativeFonts.ForText(small, lesson));
        }
    }
}
