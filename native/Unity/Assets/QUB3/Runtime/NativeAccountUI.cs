using System;
using UnityEngine;
using Qub3.Native;

namespace Qub3.UnityClient
{
    // IMGUI on-screen text entry only; no claim of controller OS keyboard or accessible navigation.
    // Owned by NativeApp on the Unity main thread. Never persist secrets to disk or PlayerPrefs.
    public sealed class NativeAccountUI
    {
        public enum Form
        {
            SignIn,
            Signup,
            Recovery,
            Discord,
            Password,
            Naming,
        }

        public Form Current;
        public bool DiscordAvailable;
        public string DiscordCode = "", DiscordHandle = "", DiscordAction = "login";
        public string User = "",
            Password = "",
            PilotName = "",
            Invite = "",
            OldPassword = "";
        public string Message = "";
        // Remember-me: the checkbox is opt-in and never persisted here; secrets live only in the OS vault.
        public bool Remember;
        public string RememberedUser = "";
        public enum PendingAction { None, Restore, Forget }
        public PendingAction Pending;
        bool restoreArmed = true;
        public PendingAction TakePending() { var p = Pending; Pending = PendingAction.None; return p; }
        public string Field = "";
        GUIStyle fieldStyle,
            buttonStyle,
            smallStyle;
#if UNITY_5_3_OR_NEWER
        int themeRevision = -1;
#endif
        // Optional styles supplied by NativeApp (real fonts and textures). Null falls back to local styles.
        public GUIStyle TabStyle,
            TabSelectedStyle,
            SubmitStyle,
            SecondaryButtonStyle,
            FieldStyle,
            InvalidFieldStyle,
            LabelStyle,
            HintStyle,
            ErrorStyle,
            ToggleBoxStyle,
            ToggleLabelStyle;

        public void ClearSecrets()
        {
            Password = "";
            Invite = "";
            OldPassword = "";
            DiscordCode = "";
        }

        public void ArmRestore() => restoreArmed = true;

        public void Switch(Form next)
        {
            ClearSecrets();
            Message = "";
            Field = "";
            Current = next;
            if (next == Form.Discord) { restoreArmed = false; Pending = PendingAction.None; DiscordAction = "login"; }
        }

        // The host calls this only for an explicit, accepted auth refusal, never a timeout,
        // disconnect, generic HTTP failure or an unclassified WebSocket close. No raw server
        // body, password, cookie or ban reason is retained in the form.
        public void Present(AccountException refusal)
        {
            if (refusal == null) throw new ArgumentNullException(nameof(refusal));
            Field = "";
            switch (refusal.Problem)
            {
                case AccountProblem.TestingEnded:
                    Message = "Testing access for this account has ended. Ask Yanni.";
                    break;
                case AccountProblem.AccountDisabled:
                    Message = "This account is switched off. Ask Yanni.";
                    break;
                case AccountProblem.SignInRequired:
                    ClearSecrets();
                    Current = Form.SignIn;
                    Message = "Your sign-in is no longer accepted. Sign in again before changing your password.";
                    break;
                default:
                    // Like the browser, show the server's own wording for a refused request
                    // (bad username, taken name, wrong password, rate limit). AccountApi has
                    // already bounded it. Outages and unreadable replies stay generic, and
                    // none of this changes the form or claims an expiry or ban.
                    if (refusal.StatusCode >= 400 && refusal.StatusCode < 500
                        && refusal.Message != "Invalid account response.")
                    {
                        Message = refusal.Message;
                        Field = refusal.Field ?? "";
                    }
                    else Message = "Account request could not be completed. Check your details or try again.";
                    break;
            }
        }

        public void BeginNaming()
        {
            Switch(Form.Naming);
            Message = "Other pilots see it in space, in chat and on the ladder. You can change it later in the menu.";
        }

        public void PresentNameOutcome(AccountNameOutcome result) => PresentNameOutcome(result, null);

        public void PresentNameOutcome(AccountNameOutcome result, string serverMessage)
        {
            if (Current != Form.Naming || result == AccountNameOutcome.None) return;
            Message = result == AccountNameOutcome.Named
                ? "Saved."
                : !string.IsNullOrWhiteSpace(serverMessage) ? serverMessage.Trim() : "Try another name.";
            Field = result == AccountNameOutcome.Refused ? "name" : "";
        }

        // Only an accepted, typed server refusal may invoke this path. A pilot ban is a
        // WebSocket refusal, not an HTTP login failure; never sign out based on a network error.
        public void PresentServerRefusal(AccountServerProblem problem)
        {
            if (problem != AccountServerProblem.SignInRequired
                && problem != AccountServerProblem.PilotBanned) return;
            ClearSecrets();
            Field = "";
            if (problem == AccountServerProblem.SignInRequired)
            {
                Current = Form.SignIn;
                Message = "The server ended this sign-in. Sign in again to continue.";
            }
            else
                Message = "This pilot is banned. Contact the server administrator for details.";
        }

        bool IsInformationalMessage() =>
            (Current == Form.Naming && string.IsNullOrEmpty(Field))
            || Message == "Remembered sign-in forgotten."
            || Message == "Your existing tester pilot was carried over."
            || (Message != null && Message.StartsWith("Password updated.", StringComparison.Ordinal));

        GUIStyle FieldStyleFor(string fieldName, GUIStyle fallback) =>
            Field == fieldName && InvalidFieldStyle != null ? InvalidFieldStyle : fallback;

        void DrawMessage()
        {
            if (string.IsNullOrEmpty(Message)) return;
            var style = IsInformationalMessage()
                ? (LabelStyle ?? smallStyle)
                : (ErrorStyle ?? LabelStyle ?? smallStyle);
            GUILayout.Label(Message, NativeFonts.ForText(style, Message));
        }

        bool Tab(string text, bool selected) =>
            GUILayout.Button(text, (selected ? TabSelectedStyle : TabStyle) ?? buttonStyle);

        static bool SubmitKey(string control)
        {
#if UNITY_5_3_OR_NEWER
            var e = Event.current;
            if (e == null || e.type != EventType.KeyDown
                || (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter)
                || GUI.GetNameOfFocusedControl() != control)
                return false;
            e.Use();
            GUIUtility.keyboardControl = 0;
            return true;
#else
            return false;
#endif
        }

        static void SetControlName(string control)
        {
#if UNITY_5_3_OR_NEWER
            GUI.SetNextControlName(control);
#endif
        }

        static string PasswordField(string value, char mask, GUIStyle style)
        {
            // Unity's GUILayout.PasswordField measures and margins against GUI.skin.textField
            // while drawing with the passed style. Temporarily match GUI.skin.textField so
            // password inputs share GUILayout.TextField's 36px height and zero horizontal margin.
            var prior = GUI.skin.textField;
            GUI.skin.textField = style;
            try
            {
                return GUILayout.PasswordField(value, mask, style);
            }
            finally
            {
                GUI.skin.textField = prior;
            }
        }

        public void Draw(bool busy, Action<Form> submit)
        {
#if UNITY_5_3_OR_NEWER
            bool rebuildTheme = themeRevision != NativeUiTheme.Revision;
            if (rebuildTheme) themeRevision = NativeUiTheme.Revision;
            if (fieldStyle == null || rebuildTheme)
#else
            if (fieldStyle == null)
#endif
            {
                if (fieldStyle == null)
                {
                    fieldStyle = NativeFonts.Apply(
                        new GUIStyle(GUI.skin.textField)
                        {
                            fontSize = 16,
                            fixedHeight = 36,
                            padding = new RectOffset(10, 10, 6, 6),
                            margin = new RectOffset(0, 0, 2, 6),
                        },
                        NativeFonts.Face.ChakraRegular
                    );
                    buttonStyle = NativeFonts.Apply(
                        new GUIStyle(GUI.skin.button) { fontSize = 15, fixedHeight = 36 },
                        NativeFonts.Face.ChakraSemiBold
                    );
                    smallStyle = NativeFonts.Apply(
                        new GUIStyle(GUI.skin.label)
                        {
                            fontSize = 13,
                            wordWrap = true,
                            margin = new RectOffset(0, 0, 10, 3),
                            padding = new RectOffset(0, 0, 2, 2),
                        },
                        NativeFonts.Face.ChakraRegular
                    );
                }
#if UNITY_5_3_OR_NEWER
                var ink = NativeUiTheme.Ink;
                smallStyle.normal.textColor = smallStyle.hover.textColor = ink;
                fieldStyle.normal.textColor = fieldStyle.hover.textColor = fieldStyle.focused.textColor = ink;
                buttonStyle.normal.textColor = buttonStyle.hover.textColor = buttonStyle.focused.textColor = ink;
#endif
            }
            var activeFieldStyle = FieldStyle ?? fieldStyle;
            var activeLabelStyle = LabelStyle ?? smallStyle;
            var activeHintStyle = HintStyle ?? smallStyle;
            var activeSecondaryButtonStyle = SecondaryButtonStyle ?? buttonStyle;
            bool priorEnabled = GUI.enabled;
            if (restoreArmed && !busy && Current == Form.SignIn)
            {
                // One automatic attempt per sign-in screen: the host looks for a remembered session.
                restoreArmed = false;
                Pending = PendingAction.Restore;
                submit(Form.SignIn);
                return;
            }
            // Freeze both the active form and inputs until the current request completes.
            // IMGUI events can otherwise switch form while an async result is in flight.
            GUI.enabled = !busy;
            if (Current != Form.Password && Current != Form.Naming)
            {
                GUILayout.BeginHorizontal();
                if (Tab("Sign in", Current == Form.SignIn))
                    Switch(Form.SignIn);
                if (Tab("Create account", Current == Form.Signup))
                    Switch(Form.Signup);
                if (DiscordAvailable && Tab("Discord", Current == Form.Discord))
                    Switch(Form.Discord);
                if (Tab("Help", Current == Form.Recovery))
                    Switch(Form.Recovery);
                GUILayout.EndHorizontal();
            }
            bool enterSubmit = false;
            if (Current == Form.Naming)
            {
                enterSubmit = SubmitKey("accountNaming");
                GUILayout.Label("Pilot name (up to 16 characters: letters, numbers, spaces, . or -)", activeLabelStyle);
                var nameStyle = FieldStyleFor("name", activeFieldStyle);
                SetControlName("accountNaming");
                PilotName = GUILayout.TextField(PilotName, NativeFonts.ForText(nameStyle, PilotName));
            }
            if (Current == Form.Recovery)
            {
                GUILayout.Label("Forgot your password? Ask Yanni for a temporary one.", activeLabelStyle);
                GUI.enabled = priorEnabled;
                DrawMessage();
                return;
            }
            if (Current == Form.Discord)
            {
                GUILayout.Space(6);
                GUILayout.BeginHorizontal();
                if (Tab("Sign in", DiscordAction == "login") && DiscordAction != "login")
                { ClearSecrets(); Message = ""; DiscordAction = "login"; }
                if (Tab("Link account", DiscordAction == "link") && DiscordAction != "link")
                { ClearSecrets(); Message = ""; DiscordAction = "link"; }
                if (Tab("Unlink", DiscordAction == "unlink") && DiscordAction != "unlink")
                { ClearSecrets(); Message = ""; DiscordAction = "unlink"; }
                GUILayout.EndHorizontal();
                if (DiscordAction != "unlink")
                {
                    GUILayout.Label("Use /login in the QUB3 Discord. Paste only your own private code within 3 minutes.", activeHintStyle);
#if UNITY_5_3_OR_NEWER
                    if (GUILayout.Button("OPEN QUB3 DISCORD", activeSecondaryButtonStyle))
                        Application.OpenURL("https://discord.gg/4vnbqaAFzq");
#endif
                    GUILayout.Label("Single-use code", activeLabelStyle);
                    SetControlName("discordCode");
                    DiscordCode = PasswordField(DiscordCode, '*', activeFieldStyle);
                    if (DiscordAction == "login")
                        GUILayout.Label("First time? Choose Link account above.", activeHintStyle);
                    else
                    {
                        GUILayout.Label("Your Discord username", activeLabelStyle);
                        DiscordHandle = GUILayout.TextField(DiscordHandle, activeFieldStyle);
                    }
                }
                else GUILayout.Label("Disconnect Discord and end other QUB3 sessions. You can still play with your password.", activeHintStyle);
                if (DiscordAction != "login")
                {
                    GUILayout.Label("QUB3 username", activeLabelStyle);
                    User = GUILayout.TextField(User, activeFieldStyle);
                    GUILayout.Label("QUB3 password", activeLabelStyle);
                    Password = PasswordField(Password, '*', activeFieldStyle);
                }
            }
            else if (Current == Form.Password)
            {
                enterSubmit = SubmitKey("accountOldPassword") || SubmitKey("accountNewPassword");
                GUILayout.Label("Current password", activeLabelStyle);
                SetControlName("accountOldPassword");
                OldPassword = PasswordField(
                    OldPassword,
                    '*',
                    NativeFonts.ForText(FieldStyleFor("old", activeFieldStyle), "*")
                );
                GUILayout.Label(
                    "New password (8–200 characters)",
                    NativeFonts.ForText(activeLabelStyle, "New password (8–200 characters)")
                );
                SetControlName("accountNewPassword");
                Password = PasswordField(
                    Password,
                    '*',
                    NativeFonts.ForText(FieldStyleFor("pass", activeFieldStyle), "*")
                );
            }
            else if (Current != Form.Naming)
            {
                GUILayout.Label("Username", activeLabelStyle);
                var userStyle = FieldStyleFor("user", activeFieldStyle);
                User = GUILayout.TextField(User, NativeFonts.ForText(userStyle, User));
                if (Current == Form.Signup)
                    GUILayout.Label("3 to 20 characters: letters, numbers, _ . or -. Only you see it.", activeHintStyle);
                GUILayout.Label("Password", activeLabelStyle);
                Password = PasswordField(
                    Password,
                    '*',
                    NativeFonts.ForText(FieldStyleFor("pass", activeFieldStyle), "*")
                );
                if (Current == Form.Signup)
                {
                    GUILayout.Label("At least 8 characters.", activeHintStyle);
                    GUILayout.Label("Pilot name (up to 16 characters)", activeLabelStyle);
                    var pilotStyle = FieldStyleFor("name", activeFieldStyle);
                    PilotName = GUILayout.TextField(
                        PilotName,
                        NativeFonts.ForText(pilotStyle, PilotName)
                    );
                    GUILayout.Label("What other pilots see in space and on the ladder.", activeHintStyle);
                }
                GUILayout.Space(6);
                GUILayout.BeginHorizontal();
                Remember = GUILayout.Toggle(Remember, "", ToggleBoxStyle ?? smallStyle);
                if (GUILayout.Button("Remember me", ToggleLabelStyle ?? smallStyle))
                    Remember = !Remember;
                GUILayout.EndHorizontal();
                GUILayout.Space(6);
                if (Current == Form.SignIn && RememberedUser.Length > 0)
                {
                    string forgetCaption = "FORGET REMEMBERED SIGN-IN (" + RememberedUser + ")";
                    if (GUILayout.Button(forgetCaption, NativeFonts.ForText(activeSecondaryButtonStyle, forgetCaption)))
                    {
                        Pending = PendingAction.Forget;
                        submit(Form.SignIn);
                        return;
                    }
                }
            }
            DrawMessage();
            GUILayout.Space(6);
            string submitCaption = busy ? "PLEASE WAIT…"
                : Current == Form.Discord ? (DiscordAction == "link" ? "LINK ACCOUNT & SIGN IN"
                    : DiscordAction == "unlink" ? "UNLINK & SIGN IN" : "SIGN IN WITH DISCORD")
                : Current == Form.Signup ? "CREATE ACCOUNT"
                : Current == Form.Password ? "CHANGE PASSWORD"
                : Current == Form.Naming ? "CHOOSE PILOT NAME"
                : "SIGN IN";
            if (GUILayout.Button(submitCaption, NativeFonts.ForText(SubmitStyle ?? buttonStyle, submitCaption)) || enterSubmit)
                submit(Current);
            if (Current == Form.Password && GUILayout.Button("CANCEL", NativeFonts.ForText(activeSecondaryButtonStyle, "CANCEL")))
                Switch(Form.SignIn);
            GUI.enabled = priorEnabled;
        }
    }
}
