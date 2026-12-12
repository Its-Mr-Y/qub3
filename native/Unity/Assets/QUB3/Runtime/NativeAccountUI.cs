using System;
using UnityEngine;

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
            Password,
        }

        public Form Current;
        public string User = "",
            Password = "",
            PilotName = "",
            Invite = "",
            OldPassword = "";
        public string Message = "";
        public string Field = "";
        GUIStyle fieldStyle,
            buttonStyle,
            smallStyle;

        public void ClearSecrets()
        {
            Password = "";
            Invite = "";
            OldPassword = "";
        }

        public void Switch(Form next)
        {
            ClearSecrets();
            Message = "";
            Field = "";
            Current = next;
        }

        public void Draw(bool busy, Action<Form> submit)
        {
            if (fieldStyle == null)
            {
                fieldStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.textField) { fontSize = 18, fixedHeight = 34 },
                    NativeFonts.Face.ChakraRegular
                );
                buttonStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.button) { fontSize = 16, fixedHeight = 36 },
                    NativeFonts.Face.ChakraSemiBold
                );
                smallStyle = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 13,
                        wordWrap = true,
                        margin = new RectOffset(4, 4, 8, 3),
                        padding = new RectOffset(0, 0, 2, 2),
                    },
                    NativeFonts.Face.ChakraRegular
                );
            }
            bool priorEnabled = GUI.enabled;
            // Freeze both the active form and inputs until the current request completes.
            // IMGUI events can otherwise switch form while an async result is in flight.
            GUI.enabled = !busy;
            if (Current != Form.Password)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("SIGN IN", buttonStyle))
                    Switch(Form.SignIn);
                if (GUILayout.Button("CREATE", buttonStyle))
                    Switch(Form.Signup);
                if (GUILayout.Button("HELP", buttonStyle))
                    Switch(Form.Recovery);
                GUILayout.EndHorizontal();
            }
            if (Current == Form.Recovery)
            {
                GUILayout.Label(
                    "Forgot your password? Ask Yanni for a temporary one. "
                        + "This server has no public email recovery or reset endpoint. "
                        + "A temporary password is issued by the server administrator; sign in with it, "
                        + "then change it from the flight menu.",
                    smallStyle
                );
                GUI.enabled = priorEnabled;
                return;
            }
            if (Current == Form.Password)
            {
                GUILayout.Label("Current password", smallStyle);
                OldPassword = GUILayout.PasswordField(
                    OldPassword,
                    '*',
                    NativeFonts.ForText(fieldStyle, "*")
                );
                GUILayout.Label(
                    "New password (8–200 characters)",
                    NativeFonts.ForText(smallStyle, "New password (8–200 characters)")
                );
                Password = GUILayout.PasswordField(
                    Password,
                    '*',
                    NativeFonts.ForText(fieldStyle, "*")
                );
            }
            else
            {
                if (Current == Form.Signup)
                {
                    GUILayout.Label(
                        "Tester password (required unless tester gate cookie exists)",
                        smallStyle
                    );
                    Invite = GUILayout.PasswordField(
                        Invite,
                        '*',
                        NativeFonts.ForText(fieldStyle, "*")
                    );
                }
                GUILayout.Label("Username", smallStyle);
                User = GUILayout.TextField(User, NativeFonts.ForText(fieldStyle, User));
                GUILayout.Label("Password", smallStyle);
                Password = GUILayout.PasswordField(
                    Password,
                    '*',
                    NativeFonts.ForText(fieldStyle, "*")
                );
                if (Current == Form.Signup)
                {
                    GUILayout.Label("Pilot name (up to 16 characters)", smallStyle);
                    PilotName = GUILayout.TextField(
                        PilotName,
                        NativeFonts.ForText(fieldStyle, PilotName)
                    );
                }
            }
            GUILayout.Space(10);
            if (
                GUILayout.Button(
                    busy ? "PLEASE WAIT…"
                        : Current == Form.Signup ? "CREATE ACCOUNT"
                        : Current == Form.Password ? "CHANGE PASSWORD"
                        : "SIGN IN",
                    buttonStyle
                )
            )
                submit(Current);
            GUI.enabled = priorEnabled;
            if (!string.IsNullOrEmpty(Message))
                GUILayout.Label(
                    (string.IsNullOrEmpty(Field) ? "" : "Check " + Field + ": ") + Message,
                    NativeFonts.ForText(
                        smallStyle,
                        (string.IsNullOrEmpty(Field) ? "" : "Check " + Field + ": ") + Message
                    )
                );
            GUILayout.Label(
                "Keyboard text entry only; controller text entry and OS keyboard not supported.",
                smallStyle
            );
        }
    }
}
