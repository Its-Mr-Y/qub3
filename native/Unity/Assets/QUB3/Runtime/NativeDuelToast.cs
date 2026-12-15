using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Browser #dueltoast + centerMsg('Duel challenge'): incoming-offer HUD toast with a countdown,
    // accept/decline buttons (cursor free) and F8 / F9 hotkeys. All state comes from accepted
    // dueloffer frames; accept/decline go through the same Game.MatchControl as the menu buttons.
    public sealed class NativeDuelToast
    {
        static Color PanelFill => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? new Color(0x16 / 255f, 0x0b / 255f, 0x2c / 255f, 1f) : NativeUiTheme.SurfaceCard;
        static Color BorderColor => NativeUiTheme.AccentSoft;
        static Color AccentBarColor => NativeUiTheme.Accent;

        string announcedOffer;
        int messageSerial, themeRevision = -1;
        GUIStyle titleStyle, subStyle;
        public const Key AcceptKey = Key.F8, DeclineKey = Key.F9;

        static long NowMs => System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static bool Visible(Game game) =>
            game != null && game.CompetitiveSupported && game.Playing && game.Sector == "hub"
            && !game.Matches.InMatch && game.Matches.Finished == null
            && game.Matches.Challenge != null && game.Matches.Challenge.Incoming
            && (game.Matches.Challenge.Expires <= 0 || NowMs < game.Matches.Challenge.Expires);

        // Per-frame: system-line announcements (chat log) and hotkeys. Returns true when a key was used.
        public bool Update(Game game, Keyboard keyboard, bool menuOpen, double now)
        {
            if (game == null) { announcedOffer = null; return false; }
            var m = game.Matches;
            if (m.DuelMessageSerial != messageSerial)
            {
                messageSerial = m.DuelMessageSerial;
                if (!string.IsNullOrEmpty(m.DuelMessage)) game.Social.AddSystem(m.DuelMessage, now);
            }
            if (!Visible(game)) { if (m.Challenge == null) announcedOffer = null; return false; }
            if (announcedOffer != m.Challenge.Id)
            {
                announcedOffer = m.Challenge.Id;
                game.Social.AddSystem("Duel challenge from " + m.Challenge.From + " · " + AcceptKey + " accept / "
                    + DeclineKey + " decline", now);
            }
            if (menuOpen || keyboard == null || m.PendingAction != null) return false;
            if (keyboard[AcceptKey].wasPressedThisFrame) return game.MatchControl("duelaccept") || true;
            if (keyboard[DeclineKey].wasPressedThisFrame) return game.MatchControl("duelcancel") || true;
            return false;
        }

        public void Draw(Game game, GUIStyle heading, GUIStyle plain, GUIStyle button, bool overlayOpen = false)
        {
            if (overlayOpen || !Visible(game)) return;
            float s = NativeHUD.HudScale;
            if (s <= 0f) return;
            EnsureStyles(heading, plain);
            var o = game.Matches.Challenge;
            int secs = DuelPresentation.SecondsLeft(o.Expires, NowMs);

            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            var priorSkin = GUI.skin;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f)) * oldMatrix;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                GUI.color = Color.white;
                float cw = Screen.width / s;
                float w = Mathf.Min(380f, Mathf.Max(220f, cw * .9f));
                float padX = 16f, padY = 10f, gap = 8f, btnH = 34f;
                float innerW = w - padX * 2f;
                string title = "DUEL CHALLENGE · " + DuelPresentation.Toast(o.From);
                string sub = (secs >= 0 ? secs + " s · " : "") + AcceptKey + " accept · " + DeclineKey + " decline";
                var resolvedTitle = NativeFonts.ForText(titleStyle, title);
                var resolvedSub = NativeFonts.ForText(subStyle, sub);
                float titleH = Mathf.Max(22f, resolvedTitle.CalcHeight(new GUIContent(title), innerW));
                float subH = Mathf.Max(18f, resolvedSub.CalcHeight(new GUIContent(sub), innerW));
                float h = padY * 2f + titleH + subH + gap + btnH;
                float x = (cw - w) * .5f, y = 104f;

                var box = new Rect(x, y, w, h);
                NativeMenuSkin.Fill(box, PanelFill);
                NativeMenuSkin.Fill(new Rect(box.x, box.y, box.width, 2f), AccentBarColor);
                NativeMenuSkin.Fill(new Rect(box.x, box.yMax - 1f, box.width, 1f), BorderColor);
                NativeMenuSkin.Fill(new Rect(box.x, box.y + 1f, 1f, box.height - 2f), BorderColor);
                NativeMenuSkin.Fill(new Rect(box.xMax - 1f, box.y + 1f, 1f, box.height - 2f), BorderColor);

                GUI.Label(new Rect(x + padX, y + padY, innerW, titleH), title, resolvedTitle);
                GUI.Label(new Rect(x + padX, y + padY + titleH, innerW, subH), sub, resolvedSub);

                float btnY = y + padY + titleH + subH + gap;
                float btnW = (innerW - 10f) * .5f;
                bool idle = game.Matches.PendingAction == null;
                bool en = GUI.enabled; GUI.enabled = en && idle;
                if (GUI.Button(new Rect(x + padX, btnY, btnW, btnH), "Accept duel", NativeMenuSkin.Primary(false)))
                    game.MatchControl("duelaccept");
                if (GUI.Button(new Rect(x + padX + btnW + 10f, btnY, btnW, btnH), "Decline", NativeMenuSkin.Button(false)))
                    game.MatchControl("duelcancel");
                GUI.enabled = en;
            }
            finally
            {
                GUI.skin = priorSkin;
                GUI.color = oldColor;
                GUI.matrix = oldMatrix;
            }
        }

        void EnsureStyles(GUIStyle heading, GUIStyle plain)
        {
            if (titleStyle != null && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            titleStyle = NativeFonts.Apply(new GUIStyle(heading ?? GUI.skin.label)
            {
                fontSize = 15,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            titleStyle.normal.textColor = NativeUiTheme.Ink;

            subStyle = NativeFonts.Apply(new GUIStyle(plain ?? GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                richText = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            subStyle.normal.textColor = NativeUiTheme.InkDim;
        }
    }
}
