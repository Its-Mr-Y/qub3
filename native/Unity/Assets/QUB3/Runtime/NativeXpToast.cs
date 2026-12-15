using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser #xpbar: when a skill value rises during play, shows "<Skill> · Level N · P% · X XP to next"
    // over a 14px bar for 4 s, rotating every 1.2 s when several skills rose. The first profile sample
    // after a game object appears is only a baseline, so loading a profile never toasts.
    [DefaultExecutionOrder(912)]
    public sealed class NativeXpToast : MonoBehaviour
    {
        const float ShowSeconds = 4f, RotateSeconds = 1.2f, SampleSeconds = .25f, BarHeight = 14f, BottomCss = 164f;
        const int SkillMax = 60;
        static Color Ally => NativeUiTheme.Accent;
        static Color BarBorder => NativeUiTheme.Border;
        static Color BarBack => NativeUiTheme.SurfaceCard;
        static Color HeadBack => NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .88f);
        static Color Ink => NativeUiTheme.Ink;

        NativeApp app;
        Game lastGame;
        Dictionary<string, double> baseline;
        readonly Dictionary<string, float> gainAt = new Dictionary<string, float>();
        readonly List<string> active = new List<string>();
        float nextSample;
        int themeRevision = -1;
        GUIStyle headStyle, headShadowStyle;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeXpToast>() == null)
                host.gameObject.AddComponent<NativeXpToast>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now < nextSample) return;
            nextSample = now + SampleSeconds;

            Game game = app != null ? app.CurrentGame : null;
            if (game != lastGame)
            {
                lastGame = game;
                baseline = null;
                gainAt.Clear();
            }
            if (game == null) return;
            var skills = game.Station.Profile?["skills"] as JObject;
            if (skills == null) return;

            if (baseline == null)
            {
                baseline = new Dictionary<string, double>();
                foreach (var def in SkillProgressDetails.All) baseline[def.Key] = Read(skills, def.Key);
                return;
            }

            bool playing = game.Playing && game.LocalAlive;
            foreach (var def in SkillProgressDetails.All)
            {
                double value = Read(skills, def.Key);
                if (playing && value > baseline[def.Key]) gainAt[def.Key] = now;
                baseline[def.Key] = value;
            }
        }

        static double Read(JObject skills, string key)
        {
            JToken token = skills?[key];
            return token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Float)
                ? System.Math.Max(0, (double)token) : 0;
        }

        // Same progression as the browser S.levelOf over XP_AT.
        static int LevelOf(JArray table, double xp)
        {
            int level = 1;
            while (level < SkillMax && xp >= (double)table[level + 1]) level++;
            return level;
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || app == null || app.IsOverlayOpen) return;
            Game game = app.CurrentGame;
            if (game == null || !game.Playing || !game.LocalAlive) return;
            var table = StationUI.Catalog?["XP_AT"] as JArray;
            if (table == null || table.Count <= SkillMax) return;

            float now = Time.realtimeSinceStartup;
            active.Clear();
            foreach (var def in SkillProgressDetails.All)
                if (gainAt.TryGetValue(def.Key, out float t) && now - t < ShowSeconds) active.Add(def.Key);
            if (active.Count == 0) return;

            string key = active[(int)(now / RotateSeconds) % active.Count];
            string name = null;
            foreach (var def in SkillProgressDetails.All) if (def.Key == key) name = def.Name;
            if (name == null) return;

            double xp = Read(game.Station.Profile?["skills"] as JObject, key);
            int lv = LevelOf(table, xp);
            double from = (double)table[lv], to = lv < SkillMax ? (double)table[lv + 1] : from;
            double pct = to > from ? System.Math.Max(0, System.Math.Min(100, (xp - from) * 100.0 / (to - from))) : 100;
            double next = System.Math.Max(0, to - xp);
            string text = name + " · Level " + lv + " · "
                + (lv < SkillMax ? System.Math.Floor(pct) + "% · " + System.Math.Ceiling(next) + " XP to next" : "Max level");

            float scale = NativeHUD.HudScale;
            if (scale <= 0) return;

            if (headStyle == null || themeRevision != NativeUiTheme.Revision)
            {
                themeRevision = NativeUiTheme.Revision;
                headStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleLeft,
                    wordWrap = false,
                    richText = false,
                    padding = new RectOffset(6, 6, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                }, NativeFonts.Face.OxaniumSemiBold);
                headStyle.normal.textColor = Ink;
                headShadowStyle = new GUIStyle(headStyle);
                headShadowStyle.normal.textColor = Color.black;
            }

            int oldDepth = GUI.depth;
            Matrix4x4 old = GUI.matrix;
            Color prev = GUI.color;
            GUI.depth = -20;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * old;
            try
            {
                float w = Screen.width / scale, h = Screen.height / scale;
                float x = w * .30f, width = w * .40f;
                float barTop = h - BottomCss - BarHeight;
                float headHeight = 21f;
                float headTop = barTop - headHeight;

                GUI.color = HeadBack;
                GUI.DrawTexture(new Rect(x, headTop, width, headHeight), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(x, headTop + 1f, width, headHeight), text, NativeFonts.ForText(headShadowStyle, text));
                GUI.Label(new Rect(x, headTop, width, headHeight), text, NativeFonts.ForText(headStyle, text));

                GUI.color = BarBorder;
                GUI.DrawTexture(new Rect(x, barTop, width, BarHeight), Texture2D.whiteTexture);
                GUI.color = BarBack;
                GUI.DrawTexture(new Rect(x + 1f, barTop + 1f, width - 2f, BarHeight - 2f), Texture2D.whiteTexture);
                GUI.color = Ally;
                GUI.DrawTexture(new Rect(x + 1f, barTop + 1f, (width - 2f) * (float)(pct / 100.0), BarHeight - 2f), Texture2D.whiteTexture);
            }
            finally
            {
                GUI.color = prev;
                GUI.matrix = old;
                GUI.depth = oldDepth;
            }
        }
    }
}
