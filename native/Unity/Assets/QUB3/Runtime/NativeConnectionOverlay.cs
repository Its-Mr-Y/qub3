using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Self-attaching connection overlay (browser #net "Server unreachable, retrying" + ping HUD +
    // refused notices). Draws above everything: reconnect banner, refusal/kick/ban banner, ping.
    public sealed class NativeConnectionOverlay : MonoBehaviour
    {
        NativeApp app;
        GUIStyle head, body, small;
        Texture2D panel;
        int themeRevision = -1;

        static Color LineColor => NativeUiTheme.Border;
        static Color InkColor => NativeUiTheme.Ink;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var host = FindFirstObjectByType<NativeApp>();
            if (host != null && host.GetComponent<NativeConnectionOverlay>() == null)
                host.gameObject.AddComponent<NativeConnectionOverlay>();
        }

        void Awake() { app = GetComponent<NativeApp>(); }

        void OnDestroy()
        {
            if (panel != null) { Destroy(panel); panel = null; }
        }

        void Styles()
        {
            if (head != null && panel != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            if (panel != null) Destroy(panel);
            panel = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            panel.SetPixel(0, 0, NativeUiTheme.WithAlpha(NativeUiTheme.Surface, .90f)); panel.Apply();
            head = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            { fontSize = 18, alignment = TextAnchor.MiddleCenter }, NativeFonts.Face.OxaniumSemiBold);
            head.normal.textColor = Color.white;
            body = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            { fontSize = 13, alignment = TextAnchor.UpperCenter, wordWrap = true }, NativeFonts.Face.ChakraMedium);
            body.normal.textColor = Color.white;
            small = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            small.normal.textColor = Color.white;
        }

        void OnGUI()
        {
            if (app == null || Event.current.type != EventType.Repaint) return;
            var game = app.CurrentGame;
            var session = game?.Session;
            if (session == null) return;
            GUI.depth = -1000;
            Styles();
            if (game.Fatal)
            {
                string notice = session.RefusalNotice;
                if (!string.IsNullOrEmpty(notice)) Banner("DISCONNECTED", notice, NativeUiTheme.Danger);
                return;
            }
            if (session.Stopped) return;
            if (!session.Connected && (game.Welcomed || session.ReconnectAttempt > 0))
            {
                NetLinkPresentation.Reconnecting(session.ReconnectAttempt, Clock.Milliseconds,
                    session.DroppedAtMs, session.NextRetryAtMs, out string h, out string d);
                Banner(h, d, NativeUiTheme.Gold);
                return;
            }
            if (session.Connected && game.Playing && session.PingMs >= 0)
            {
                if (app.IsOverlayOpen) return;
                float s = NativeHUD.HudScale;
                if (s <= 0f) return;
                int g = NetLinkPresentation.PingGrade(session.PingMs);
                string pingText = NetLinkPresentation.PingText(session.PingMs);
                small.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * s));
                var pingStyle = NativeFonts.ForText(small, pingText);
                if (!ReferenceEquals(pingStyle, small))
                {
                    pingStyle.fontSize = small.fontSize;
                    pingStyle.alignment = small.alignment;
                }
                var old = GUI.color;
                GUI.color = g == 0 ? NativeUiTheme.WithAlpha(NativeUiTheme.InkDim, 0.92f)
                    : g == 1 ? NativeUiTheme.WithAlpha(NativeUiTheme.Gold, 0.95f) : NativeUiTheme.WithAlpha(NativeUiTheme.Danger, 0.95f);
                GUI.Label(new Rect(16f * s, 18f * s, 260f * s, 18f * s), pingText, pingStyle);
                GUI.color = old;
            }
        }

        void Banner(string title, string text, Color accent)
        {
            float w = Mathf.Min(620, Screen.width - 40), x = (Screen.width - w) / 2, y = 56;
            GUIStyle headStyle = NativeFonts.ForText(head, title);
            GUIStyle bodyStyle = NativeFonts.ForText(body, text);
            float bh = bodyStyle.CalcHeight(new GUIContent(text), w - 24);
            var box = new Rect(x, y, w, 40 + bh + 12);
            GUI.DrawTexture(box, panel);
            var old = GUI.color;
            GUI.color = LineColor;
            GUI.DrawTexture(new Rect(box.x, box.y, box.width, 1), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.x, box.yMax - 1, box.width, 1), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.x, box.y, 1, box.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(box.xMax - 1, box.y, 1, box.height), Texture2D.whiteTexture);
            GUI.color = accent;
            GUI.DrawTexture(new Rect(box.x, box.y, box.width, 2), Texture2D.whiteTexture);
            GUI.Label(new Rect(box.x, box.y + 6, box.width, 28), title, headStyle);
            GUI.color = InkColor;
            GUI.Label(new Rect(box.x + 12, box.y + 36, w - 24, bh + 6), text, bodyStyle);
            GUI.color = old;
        }
    }
}
