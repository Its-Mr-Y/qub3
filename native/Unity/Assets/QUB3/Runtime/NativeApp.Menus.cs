using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Flight-deck / Esc-menu parity pieces (MENU-PARITY): queue status lines and the sector leave
    // button. All text is plain (richText off); nothing here
    // grants state locally: leave is the same {t:"leave"} frame the browser sends.
    public sealed partial class NativeApp
    {
        double leaveArmedAt = -100;
        GUIStyle plainSmall;

        void ResetLeaveArm()
        {
            leaveArmedAt = -100;
            matchPanel?.ResetLeaveConfirm();
        }

        GUIStyle PlainText(GUIStyle small)
        {
            if (plainSmall == null || plainSmall.fontSize != small.fontSize)
                plainSmall = new GUIStyle(small) { richText = false, wordWrap = true };
            return plainSmall;
        }

        string QueueLineText() => game == null || !game.CompetitiveSupported ? ""
            : MenuParity.QueueLine(game.Matches.Queued, game.Matches.QueueMode, game.Matches.QueueCount,
                game.Matches.QueueSeconds, !string.IsNullOrEmpty(game.Sector) && game.Sector != "tut"
                && !CompetitiveMatchState.Arena(game.Sector));

        // Source #qline (_head.html): one centred line at top 122px, 13px Chakra Regular, panel
        // padding 5/14, rgba(6,9,15,.7) fill, 1px #3ee8d2 border, ink #e9eff1. Sizes scale with HudScale.
        GUIStyle queueHudStyle;

        // Source #qline: small HUD line while queued from inside a sector.
        void DrawQueueHud(GUIStyle small)
        {
            if (game == null || menu || !game.Playing || game.Fatal) return;
            string line = QueueLineText();
            if (line.Length == 0) return;
            float s = NativeHUD.HudScale;
            if (queueHudStyle == null)
                queueHudStyle = NativeFonts.Apply(new GUIStyle { richText = false, wordWrap = false, alignment = TextAnchor.MiddleCenter },
                    NativeFonts.Face.ChakraRegular);
            queueHudStyle.fontSize = Mathf.RoundToInt(13 * s);
            queueHudStyle.normal.textColor = new Color(0xf3 / 255f, 0xec / 255f, 0xff / 255f);
            var resolved = NativeFonts.ForText(queueHudStyle, line);
            if (!ReferenceEquals(resolved, queueHudStyle))
            {
                resolved.fontSize = queueHudStyle.fontSize;
                resolved.normal.textColor = queueHudStyle.normal.textColor;
            }
            Vector2 text = resolved.CalcSize(new GUIContent(line));
            float padX = 14 * s, padY = 5 * s;
            float w = Mathf.Ceil(text.x + padX * 2 + 2), h = Mathf.Ceil(text.y + padY * 2 + 2);
            var box = new Rect(Mathf.Round((Screen.width - w) / 2f), 122 * s, w, h);
            if (Event.current.type == EventType.Repaint)
            {
                var prior = GUI.color;
                GUI.color = new Color(1f, 0x4d / 255f, 0xb8 / 255f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = new Color(16f / 255f, 9f / 255f, 30f / 255f, .82f);
                GUI.DrawTexture(new Rect(box.x + 1, box.y + 1, box.width - 2, box.height - 2), Texture2D.whiteTexture);
                GUI.color = prior;
            }
            GUI.Label(new Rect(box.x + 1 + padX, box.y + 1 + padY, box.width - 2 - padX * 2, box.height - 2 - padY * 2),
                line, resolved);
        }

        // Esc menu: queue status + leave note/button (sector label, arming for Log off / Leave match).
        void DrawMenuQueueAndLeave(GUIStyle small)
        {
            if (game == null || game.Fatal || hostFailed || !game.Playing) return;
            string queue = QueueLineText();
            if (queue.Length > 0) GUILayout.Label(queue, NativeFonts.ForText(PlainText(small), queue));
            string sector = game.Sector;
            bool arena = CompetitiveMatchState.Arena(sector);
            if (sector == "tut" || arena || string.IsNullOrEmpty(sector))
            {
                // Tutorial/arena leave buttons already exist; add the source explanatory note only.
                var m = game.Matches;
                string note = MenuParity.LeaveNote(sector, m.Mode, m.Trial != null, m.Practice == true);
                if (note.Length > 0 && (arena || sector == "tut"))
                    GUILayout.Label(note, NativeFonts.ForText(PlainText(small), note));
                return;
            }
            string label = MenuParity.LeaveLabel(sector, null, false, false);
            if (string.IsNullOrEmpty(label) || !game.Session.Connected) return;
            bool armed = Time.realtimeSinceStartupAsDouble - leaveArmedAt < MenuParity.ConfirmSeconds;
            bool confirm = MenuParity.NeedsConfirm(label);
            MenuRowButton("leave", armed && confirm ? MenuParity.ConfirmLabel : label, NativeMenuSkin.Button, true, () =>
            {
                double now = Time.realtimeSinceStartupAsDouble;
                if (confirm && now - leaveArmedAt >= MenuParity.ConfirmSeconds) leaveArmedAt = now;
                else
                {
                    leaveArmedAt = -100;
                    game.Session.Send(new JObject { ["t"] = "leave", ["mid"] = game.MatchMid });
                    ResetInput();
                }
            });
        }
    }
}
