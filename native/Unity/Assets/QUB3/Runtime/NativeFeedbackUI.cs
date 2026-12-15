using System;
using System.Threading.Tasks;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Host calls Draw only while the flight menu owns input. No background polling, persistence,
    // browser bridge, synthetic receipt or automatic submission. Keyboard text entry only.
    public sealed class NativeFeedbackUI
    {
        public readonly NativeFeedbackDraft Draft = new NativeFeedbackDraft();
        readonly NativeFeedbackNavigation navigation = new NativeFeedbackNavigation();
        static readonly string[] Categories = { "Suggestion", "Bug report", "Balance" };
        GUIStyle label, button, text;
        static Texture2D textBg, textFocusBg;
        static int textThemeRevision = -1;
        int themeRevision = -1;
        Vector2 scroll, panelScroll;
        bool focusTextRequested, textAreaFocused;

        static Texture2D Frame(Color fill, Color edge)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, x == 0 || x == size - 1 || y == 0 || y == size - 1 ? edge : fill);
            texture.Apply();
            return texture;
        }

        public void Show()
        {
            navigation.Reset();
            Draft.Show();
            focusTextRequested = true;
            textAreaFocused = false;
        }

        public void Close()
        {
            Draft.Close();
            navigation.Reset();
            focusTextRequested = false;
            textAreaFocused = false;
        }

        public void Forget()
        {
            Draft.Forget();
            navigation.Reset();
            focusTextRequested = false;
            textAreaFocused = false;
        }

        void CycleCategory(int delta)
        {
            if (Draft.Sending) return;
            int current = Array.IndexOf(Categories, Draft.Category);
            if (current < 0) current = 0;
            Draft.SetCategory(Categories[(current + delta + Categories.Length) % Categories.Length]);
        }

        void Send(Session captured, Func<Session> currentSession, bool available)
        {
            int generation = captured?.Generation ?? -1;
            // A replaced Session, generation or disconnected transport cannot accept an old receipt.
            Func<bool> valid = () => available && captured != null && captured.Connected
                && captured.Generation == generation && ReferenceEquals(currentSession?.Invoke(), captured);
            _ = Draft.Submit(captured == null ? null : captured.Feedback.Send, valid);
        }

        // Invoked exclusively by NativeApp after Pump, before menu/freecam/fire/flight dispatch.
        // Real pad edges are admitted by the host's hotplug and physical-release gate.
        public void Navigate(Gamepad pad, MenuPadPulse move, bool cancel, bool padReady, Session session,
            Func<Session> currentSession, bool available)
        {
            if (!Draft.Open) return;
            bool padActive = available && padReady && pad != null;
            var action = navigation.Step(Draft,
                padActive && move.Up,
                padActive && move.Down,
                padActive && move.Left,
                padActive && move.Right,
                padActive && pad.buttonSouth.wasPressedThisFrame,
                cancel || (padActive && pad.buttonEast.wasPressedThisFrame));
            if (action == NativeFeedbackAction.Close) Close();
            else if (action == NativeFeedbackAction.Send && available)
                Send(session, currentSession, available);
        }

        // Pass a captured Session and generation; the host must also invalidate on sign-out
        // and never display this overlay above settings/station/risk or gameplay controls.
        public void Draw(Session session, bool available, Func<Session> currentSession, Action neutralize)
        {
            int rev = NativeUiTheme.Revision;
            bool rebuild = themeRevision != rev;
            if (label == null || rebuild)
            {
                label = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, richText = false }, NativeFonts.Face.ChakraRegular);
                label.normal.textColor = NativeUiTheme.Ink;
            }
            if (button == null || button.normal.background == null || rebuild)
            {
                button = NativeFonts.Apply(new GUIStyle(NativeMenuSkin.Button(false)) { fontSize = 16, fixedHeight = 36 }, NativeFonts.Face.ChakraSemiBold);
                var selectedTab = NativeMenuSkin.Button(true).normal;
                foreach (var state in new[] { button.onNormal, button.onHover, button.onActive, button.onFocused })
                {
                    state.background = selectedTab.background;
                    state.textColor = selectedTab.textColor;
                }
            }
            if (textThemeRevision != rev || textBg == null || textFocusBg == null)
            {
                if (textBg != null) UnityEngine.Object.Destroy(textBg);
                if (textFocusBg != null) UnityEngine.Object.Destroy(textFocusBg);
                Color bg = NativeUiTheme.InputBg;
                textBg = Frame(bg, NativeUiTheme.Border);
                textFocusBg = Frame(bg, NativeUiTheme.Accent);
                textThemeRevision = rev;
            }
            if (text == null || rebuild || text.normal.background != textBg)
            {
                Color ink = NativeUiTheme.Ink;
                text = NativeFonts.Apply(new GUIStyle(GUI.skin.textArea)
                {
                    fontSize = 16,
                    wordWrap = true,
                    richText = false,
                    border = new RectOffset(3, 3, 3, 3),
                    padding = new RectOffset(12, 12, 10, 10),
                }, NativeFonts.Face.ChakraRegular);
                foreach (var state in new[] { text.normal, text.hover, text.active, text.onNormal, text.onHover, text.onActive })
                {
                    state.background = textBg;
                    state.textColor = ink;
                }
                foreach (var state in new[] { text.focused, text.onFocused })
                {
                    state.background = textFocusBg;
                    state.textColor = ink;
                }
            }
            themeRevision = rev;
            if (!Draft.Open)
            {
                if (available && GUILayout.Button("FEEDBACK", button))
                {
                    Show();
                    neutralize?.Invoke();
                }
                return;
            }
            GUILayout.Label("HELP SHAPE QUB3", label);
            const string padHint = "Tab / Shift+Tab (or Left/Right): category · Ctrl+Enter: send · Esc: close · Pad: D-pad / A / B";
            GUILayout.Label(padHint, NativeFonts.ForText(label, padHint));
            GUILayout.Label("Something missing? Something feel off? Send an idea or report directly to the developer.", label);
            if (Draft.Open)
            {
                var e = Event.current;
                if (e != null && e.type == EventType.KeyDown)
                {
                    bool ctrl = e.control || e.command;
                    if (e.keyCode == KeyCode.Tab || (e.keyCode == KeyCode.None && e.character == '\t'))
                    {
                        if (e.keyCode == KeyCode.Tab && !Draft.Sending) CycleCategory(e.shift ? -1 : 1);
                        e.Use();
                    }
                    else if (ctrl && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter
                        || (e.keyCode == KeyCode.None && (e.character == '\n' || e.character == '\r'))))
                    {
                        if ((e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && available && !Draft.Sending)
                            Send(session, currentSession, available);
                        e.Use();
                    }
                    else if (!textAreaFocused && (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow))
                    {
                        if (!Draft.Sending) CycleCategory(e.keyCode == KeyCode.LeftArrow ? -1 : 1);
                        e.Use();
                    }
                }
            }
            bool prior = GUI.enabled;
            // Like the browser dialog, closing is available even while a request is pending.
            if (GUILayout.Button((navigation.Selected == NativeFeedbackNavigation.CloseRow ? "> " : "")
                + "CLOSE FEEDBACK", button)) Close();
            GUI.enabled = !Draft.Sending;
            if (Draft.Open)
            {
                // NativePanelLayout.Menu fits to short viewports; keep Submit and receipt reachable.
                panelScroll = GUILayout.BeginScrollView(panelScroll);
                GUILayout.Label((navigation.Selected == NativeFeedbackNavigation.CategoryRow ? "> " : "")
                    + "Category", label);
                int current = Array.IndexOf(Categories, Draft.Category);
                int chosen = GUILayout.Toolbar(current < 0 ? 0 : current, Categories, button);
                if (chosen >= 0 && chosen < Categories.Length) Draft.SetCategory(Categories[chosen]);
                GUILayout.Label("Your feedback", label);
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(185));
                GUI.SetNextControlName("feedbackText");
                Draft.SetText(GUILayout.TextArea(Draft.Text, 4000, NativeFonts.ForText(text, Draft.Text), GUILayout.MinHeight(160)));
                if (focusTextRequested && Event.current.type == EventType.Repaint)
                {
                    GUI.FocusControl("feedbackText");
                    focusTextRequested = false;
                }
                if (Event.current.type == EventType.Repaint)
                    textAreaFocused = !Draft.Sending && GUIUtility.keyboardControl != 0
                        && GUI.GetNameOfFocusedControl() == "feedbackText";
                GUILayout.EndScrollView();
                GUILayout.Label(Draft.Text.Length + " / 4000", label);
                GUILayout.Label("Sent to dev@qub3.dev with your pilot name.", label);
                if (GUILayout.Button((navigation.Selected == NativeFeedbackNavigation.SendRow ? "> " : "")
                    + "SEND SUGGESTION", button)) Send(session, currentSession, available);
                GUI.enabled = prior;
                if (!string.IsNullOrEmpty(Draft.Message))
                    GUILayout.Label(Draft.Message, NativeFonts.ForText(label, Draft.Message));
                GUILayout.EndScrollView();
                if (Event.current.type == EventType.MouseDown)
                {
                    GUIUtility.keyboardControl = 0;
                    textAreaFocused = false;
                }
                return;
            }
            GUI.enabled = prior;
            if (!string.IsNullOrEmpty(Draft.Message))
                GUILayout.Label(Draft.Message, NativeFonts.ForText(label, Draft.Message));
        }
    }
}
