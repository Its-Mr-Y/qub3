using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Separate, read-only view. Native 1.7 does not negotiate tutorial matches or completion;
    // never offer a fake Fly to Hub/claim button or send tutoffer/tutdone.
    public sealed class NativeFirstOuting : MonoBehaviour
    {
        readonly FirstOutingRoute route = new FirstOutingRoute();
        GUIStyle title, body, small, action;
        static readonly Color Panel = new Color(6f / 255, 12f / 255, 20f / 255, .88f);
        static readonly Color Accent = new Color(62f / 255, 232f / 255, 210f / 255);
        void Styles()
        {
            if (title != null) return;
            title = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true }, NativeFonts.Face.OxaniumSemiBold);
            title.normal.textColor = Color.white;
            body = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true }, NativeFonts.Face.ChakraRegular);
            body.normal.textColor = new Color(.83f, .88f, .9f);
            small = new GUIStyle(body) { fontSize = 11 };
            small.normal.textColor = Accent;
            action = NativeFonts.Apply(new GUIStyle(GUI.skin.button) { fontSize = 13 }, NativeFonts.Face.ChakraSemiBold);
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
            FirstOutingGuide.Card card = visible && game != null ? FirstOutingGuide.Current(game) : null;
            // Browser G.fish/G.race overlays take precedence. Native race is owned elsewhere;
            // never infer a missing progress field as no race.
            bool fishing = game != null && game.Fishing.Phase.Snapshot != null
                && game.Fishing.Phase.Snapshot.Phase != Qub3.Native.FishingPolicy.FishingPhase.Ended;
            bool shown = game != null && FirstOutingGuide.Visible(card, game.Station.GuideProfile,
                game.Sector, visible && !app.IsOverlayOpen, fishing, false, app.View.Cockpit);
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
        public bool DrawWorkshopButton(Game game, bool focused, Action openWorkshop)
        {
            if (!WorkshopAction(game)) return false;
            Styles();
            var card = FirstOutingGuide.From(game.Station.GuideProfile, game.Sector);
            string caption = (focused ? "> " : "") + "WORKSHOP → "
                + (card.Tab == "equip" ? "Equip" : card.Tab == "refine" ? "Refine" : "Craft");
            if (GUILayout.Button(caption, NativeFonts.ForText(action, caption))) openWorkshop?.Invoke();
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
                GUILayout.Label("Flight lesson status unavailable until profile refresh.", body);
            var card = game.Playing && game.World.Ready && game.Session.Connected
                && game.Generation == game.Session.Generation
                ? FirstOutingGuide.From(profile, game.Sector) : null;
            if (card != null)
            {
                GUILayout.Label(card.Title, NativeFonts.ForText(title, card.Title));
                GUILayout.Label(card.Text, NativeFonts.ForText(body, card.Text));

            }
            else GUILayout.Label("First outing awaits accepted profile and flight state.", body);
            string lesson = named == false ? "Choose a pilot name in the browser before a flight lesson."
                : "Safe flight lesson: playable in the browser; native protocol 1.7 does not admit tutorial matches.";
            GUILayout.Label(lesson, NativeFonts.ForText(small, lesson));
        }
    }
}
