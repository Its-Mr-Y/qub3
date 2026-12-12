using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Original raceHud content; world points come exclusively from admitted Match.track.
    public static class SourceRaceHud
    {
        static readonly Color Gold = new Color(1, .824f, .353f), Cyan = new Color(.373f, .969f, .902f);
        static GUIStyle Style(int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var style = new GUIStyle(GUI.skin.label) { font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold),
                fontSize = size, alignment = align, wordWrap = false, clipping = TextClipping.Clip };
            style.normal.textColor = color;
            return style;
        }
        static string Hull(JObject catalog, string id)
        {
            var name = catalog?["HULLS"]?[id]?["name"];
            return name?.Type == JTokenType.String ? (string)name : id;
        }
        static bool FirstOutingDone(Game game, JObject catalog)
        {
            // Source firstOuting().done follows accepted flog >0; unknown stays withheld.
            if (!(game.Station.Profile?["flog"] is JObject log)
                || !(catalog?["FISH_KEYS"] is JArray sourceKeys)) return false;
            foreach (var key in sourceKeys)
            {
                var entry = log[(string)key];
                if (entry != null && (entry.Type == JTokenType.Float || entry.Type == JTokenType.Integer)
                    && (double)entry > 0) return true;
            }
            return false;
        }
        static void Label(Rect rect, string text, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            GUI.Label(rect, text, NativeFonts.ForText(Style(size, color, align), text));
        }
        public static void Draw(Game game, WorldView view, V3 visual, double now, JObject catalog = null)
        {
            var race = game.Race;
            var course = race.Track;
            if (course == null || !game.World.Ready || !game.Playing || !game.Session.Connected || game.Fatal
                || game.Generation != game.Session.Generation || game.Sector != course.Sector || !view.FlightCamera) return;
            int next = race.Running ? race.Next : 0;
            var gate = course.Gates[next];
            double distance = (visual - gate.Center).Length;
            Vector3 point = view.FlightCamera.WorldToScreenPoint(view.Relative(gate.Center));
            if (point.z > 0)
            {
                float px = Mathf.Clamp(point.x, 85, Screen.width - 85);
                float py = Mathf.Clamp(Screen.height - point.y, 40, Screen.height - 40);
                string marker = race.Running
                    ? (next == 0 ? "Finish" : "Gate " + next + "/" + (course.Gates.Length - 1))
                        + " · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m"
                    : "Time trial · " + course.Name + " · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m";
                Label(new Rect(px - 135, py - 15, 270, 30), marker, 13,
                    next == 0 ? Gold : Cyan, TextAnchor.MiddleCenter);
            }
            if (race.Running)
            {
                Label(new Rect(Screen.width / 2f - 150, 128, 300, 36), SourceRace.Format(race.Clock(now)), 28,
                    Color.white, TextAnchor.MiddleCenter);
                var pb = race.PersonalBest;
                string detail = course.Name + " · " + (pb.HasValue ? "best " + SourceRace.Format(pb) + " · " : "")
                    + "gold " + SourceRace.Format(course.Par[0]);
                Label(new Rect(Screen.width / 2f - 230, 163, 460, 24), detail, 12,
                    new Color(1, 1, 1, .72f), TextAnchor.MiddleCenter);
                if (race.SplitVisible(now))
                    Label(new Rect(Screen.width / 2f - 120, 181, 240, 24),
                        "Split " + SourceRace.Format(race.Split), 12, Cyan, TextAnchor.MiddleCenter);
                return;
            }
            // Browser hides the course card until the first outing is done and while fishing.
            if (distance >= 180 || !race.BoardKnown || !FirstOutingDone(game, catalog)
                || game.Fishing.Phase.Snapshot != null) return;
            const float x = 24, width = 360;
            int topCount = race.Top.Length == 0 ? 1 : race.Top.Length;
            float y = Screen.height * .3f;
            float height = 40 + 5 * 17 + 12 + topCount * 16;
            Color old = GUI.color;
            GUI.color = new Color(.024f, .047f, .071f, .92f);
            GUI.Box(new Rect(x, y, width, height), GUIContent.none);
            GUI.color = old;
            Label(new Rect(x + 12, y + 5, width - 24, 25), course.Name.ToUpperInvariant() + " · TIME TRIAL", 14, Gold);
            string[] rows = {
                "Fly through the gold ring to start. " + (course.Gates.Length - 1) + " gates, then back through it.",
                course.Tag, SourceRace.Risk(game.Sector),
                "Gold " + SourceRace.Format(course.Par[0]) + " · Silver " + SourceRace.Format(course.Par[1])
                    + " · Bronze " + SourceRace.Format(course.Par[2]),
                race.PersonalBest.HasValue
                    ? "Your best " + SourceRace.Format(race.PersonalBest)
                        + (race.BoardMedal >= 0 ? " · " + SourceRace.Medal(race.BoardMedal) : "")
                    : "No time set yet"
            };
            for (int i = 0; i < rows.Length; i++)
                Label(new Rect(x + 12, y + 31 + i * 17, width - 24, 17), rows[i], 11,
                    i == 2 && game.Sector != "haven" ? new Color(1, .54f, .48f)
                    : i == 1 ? Gold : new Color(1, 1, 1, .85f));
            if (race.Top.Length == 0)
                Label(new Rect(x + 12, y + 40 + rows.Length * 17, width - 24, 16),
                    "No times on the board yet.", 11, new Color(1, 1, 1, .7f));
            else
                for (int i = 0; i < race.Top.Length; i++)
                {
                    var entry = race.Top[i];
                    Label(new Rect(x + 12, y + 40 + rows.Length * 17 + i * 16, width - 24, 16),
                        (i + 1) + ". " + entry.Name + " · " + Hull(catalog, entry.Hull)
                        + " · " + SourceRace.Format(entry.Time), 11,
                        i == 0 ? Gold : new Color(1, 1, 1, .7f));
                }
        }
    }
}
