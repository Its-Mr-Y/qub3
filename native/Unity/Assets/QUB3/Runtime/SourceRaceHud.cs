using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Original raceHud content; world points come exclusively from admitted Match.track.
    public static class SourceRaceHud
    {
        static Color Gold => NativeUiTheme.Gold;
        static Color Cyan => NativeUiTheme.Secondary;
        static Color Ink => NativeUiTheme.Ink;
        static Color Dim => NativeUiTheme.InkDim;
        static Color Danger => NativeUiTheme.Danger;
        static readonly System.Collections.Generic.Dictionary<int, GUIStyle> StyleCache =
            new System.Collections.Generic.Dictionary<int, GUIStyle>();
        static int themeRevision = -1;

        static GUIStyle Style(int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            if (themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                StyleCache.Clear();
            }
            int key = ((size & 0xff) << 8) | ((bold ? 1 : 0) << 4) | (int)align;
            if (!StyleCache.TryGetValue(key, out GUIStyle style))
            {
                style = new GUIStyle(GUI.skin.label)
                {
                    font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold),
                    fontSize = size,
                    alignment = align,
                    fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                    wordWrap = false,
                    clipping = TextClipping.Clip,
                };
                StyleCache[key] = style;
            }
            style.normal.textColor = color;
            return style;
        }

        static GUIStyle Styled(int size, Color color, string text, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            var style = Style(size, color, align, bold);
            var resolved = NativeFonts.ForText(style, text);
            if (!ReferenceEquals(resolved, style)) resolved.normal.textColor = color;
            return resolved;
        }
        static string Hull(JObject catalog, string id)
        {
            var name = catalog?["HULLS"]?[id]?["name"];
            return name?.Type == JTokenType.String ? (string)name : id;
        }
        static bool FirstOutingDone(Game game, JObject catalog)
        {
            // Source firstOuting().done checks active pinned project first, then accepted flog >0; unknown stays withheld.
            var profile = game.Station.Profile;
            if (profile?["project"] is JObject proj)
            {
                bool projectDone = proj["done"]?.Type == JTokenType.Boolean && (bool)proj["done"];
                string selected = proj["selected"]?.Type == JTokenType.String ? (string)proj["selected"] : null;
                if (!projectDone && !string.IsNullOrEmpty(selected))
                    return false;
            }
            if (!(profile?["flog"] is JObject log)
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
            GUI.Label(rect, text, Styled(size, color, text, align));
        }
        static Texture2D arrowTexture;
        static Texture2D Arrow()
        {
            if (arrowTexture) return arrowTexture;
            // Right-pointing triangle (tip at +x), matching browser edgeArrow (10,0)(-6,-7)(-6,7).
            const int w = 16, h = 14;
            arrowTexture = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Race edge arrow", hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float half = (h / 2f) * (1f - x / (float)w);
                    arrowTexture.SetPixel(x, y, Mathf.Abs(y + .5f - h / 2f) <= half ? Color.white : Color.clear);
                }
            arrowTexture.Apply();
            return arrowTexture;
        }
        static void Line(Vector2 a, Vector2 b, Color color)
        {
            var saved = GUI.matrix; var old = GUI.color;
            float len = (b - a).magnitude;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - .75f, len, 1.5f), Texture2D.whiteTexture);
            GUI.color = old; GUI.matrix = saved;
        }
        static void LabelBox(float cx, float cy, string text, Color color, int size, bool bold)
        {
            GUIStyle actual = Styled(size, color, text, TextAnchor.MiddleCenter, bold);
            float cw = Screen.width / NativeHUD.HudScale; // canvas units; GUI.matrix is already scaled by Draw
            float width = Mathf.Min(actual.CalcSize(new GUIContent(text)).x, cw - 64);
            float tx = Mathf.Clamp(cx, width / 2 + 12, cw - width / 2 - 12);
            var old = GUI.color;
            GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .86f);
            GUI.DrawTexture(new Rect(tx - width / 2 - 5, cy - 10, width + 10, 20), Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(new Rect(tx - width / 2, cy - 10, width, 20), text, actual);
        }
        // Browser mark(): diamond + label when on screen in front; otherwise edge arrow + label.
        static void Mark(WorldView view, V3 world, Color color, string label, float s)
        {
            var cam = view.FlightCamera;
            Vector3 rel = view.Relative(world);
            Vector3 sp = cam.WorldToScreenPoint(rel);
            Vector3 local = cam.transform.InverseTransformPoint(rel);
            // WorldToScreenPoint is device px (bottom-left origin); convert to canvas px (top-left origin).
            float cw = Screen.width / s, ch = Screen.height / s;
            double cx = sp.x / s;
            double sy = ch - sp.y / s;
            if (ProjectedHudCues.TryMark(cx, sy, local.z, cw, ch))
            {
                Vector2 c = new Vector2((float)cx, (float)sy);
                Line(c + new Vector2(0, -9), c + new Vector2(9, 0), color);
                Line(c + new Vector2(9, 0), c + new Vector2(0, 9), color);
                Line(c + new Vector2(0, 9), c + new Vector2(-9, 0), color);
                Line(c + new Vector2(-9, 0), c + new Vector2(0, -9), color);
                LabelBox(c.x, (float)sy - 12, label, color, 13, false);
                return;
            }
            if (!ProjectedHudCues.TryEdge(local.x, local.y, cw, ch, out double ex, out double ey, out double ang)) return;
            var saved = GUI.matrix; var old = GUI.color;
            GUIUtility.RotateAroundPivot((float)(ang * 180 / Math.PI), new Vector2((float)ex, (float)ey));
            GUI.color = new Color(color.r, color.g, color.b, .9f);
            GUI.DrawTexture(new Rect((float)ex - 6, (float)ey - 7, 16, 14), Arrow());
            GUI.color = old; GUI.matrix = saved;
            LabelBox((float)ProjectedHudCues.ArrowLabelX(ex, ang, cw * .2, cw),
                (float)ProjectedHudCues.ArrowLabelY(ey, ang, ch) - 4, label, color, 12, true);
        }
        public static void Draw(Game game, WorldView view, V3 visual, double now, JObject catalog = null)
        {
            // Source HUD is in CSS px: draw everything under a HudScale matrix, then restore.
            float s = NativeHUD.HudScale;
            Matrix4x4 saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            try { DrawCanvas(game, view, visual, now, catalog, s); }
            finally { GUI.matrix = saved; }
        }
        static void DrawCanvas(Game game, WorldView view, V3 visual, double now, JObject catalog, float s)
        {
            float cw = Screen.width / s, ch = Screen.height / s;
            var race = game.Race;
            var course = race.Track;
            if (course == null || !game.World.Ready || !game.Playing || !game.Session.Connected || game.Fatal
                || game.Generation != game.Session.Generation || game.Sector != course.Sector || !view.FlightCamera) return;
            int next = race.Running ? race.Next : 0;
            var gate = course.Gates[next];
            double distance = (visual - gate.Center).Length;
            string marker = race.Running
                ? (next == 0 ? "Finish" : "Gate " + next + "/" + (course.Gates.Length - 1))
                    + " · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m"
                : "Time trial · " + course.Name + " · " + Math.Round(distance, MidpointRounding.AwayFromZero) + " m";
            Mark(view, gate.Center, race.Running && next != 0 ? Cyan : Gold, marker, s);
            if (race.Running)
            {
                Label(new Rect(cw / 2f - 150, 122, 300, 36), SourceRace.Format(race.Clock(now)), 28,
                    Ink, TextAnchor.MiddleCenter);
                var pb = race.PersonalBest;
                string detail = course.Name + " · " + (pb.HasValue ? "best " + SourceRace.Format(pb) + " · " : "")
                    + "gold " + SourceRace.Format(course.Par[0]);
                Label(new Rect(cw / 2f - 230, 154, 460, 24), detail, 12,
                    Dim, TextAnchor.MiddleCenter);
                if (race.SplitVisible(now))
                    Label(new Rect(cw / 2f - 120, 172, 240, 24),
                        "Split " + SourceRace.Format(race.Split), 12, Cyan, TextAnchor.MiddleCenter);
                return;
            }
            // Browser hides the course card until the first outing is done and while fishing.
            if (distance >= 180 || !race.BoardKnown || !FirstOutingDone(game, catalog)
                || game.Fishing.Phase.Snapshot != null) return;
            const float x = 24, width = 360;
            int topCount = race.Top.Length == 0 ? 1 : race.Top.Length;
            float y = ch * .3f;
            float height = 40 + 5 * 17 + 12 + topCount * 16;
            Color old = GUI.color;
            GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .88f);
            GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
            GUI.color = Gold;
            GUI.DrawTexture(new Rect(x, y, width, 1), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y + height - 1, width, 1), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x, y, 1, height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x + width - 1, y, 1, height), Texture2D.whiteTexture);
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
                    i == 2 && game.Sector != "haven" ? Danger
                    : i == 1 ? Gold : Ink);
            if (race.Top.Length == 0)
                Label(new Rect(x + 12, y + 40 + rows.Length * 17, width - 24, 16),
                    "No times on the board yet.", 11, Dim);
            else
                for (int i = 0; i < race.Top.Length; i++)
                {
                    var entry = race.Top[i];
                    Label(new Rect(x + 12, y + 40 + rows.Length * 17 + i * 16, width - 24, 16),
                        (i + 1) + ". " + entry.Name + " · " + Hull(catalog, entry.Hull)
                        + " · " + SourceRace.Format(entry.Time), 11,
                        i == 0 ? Gold : Dim);
                }
        }
    }
}
