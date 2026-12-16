using System;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.FishingPolicy;
using Qub3.Native.ProposedTargetAdapter;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    public sealed partial class NativeApp
    {
        void CaptureSignedOutInput(bool settingsAtFrameStart, Keyboard k, Gamepad pad)
        {
                ExpireDiscordLink();
                humanBoards.Close();
                freecam.Stop();
                socialPanel?.Retire();
                if (settingsAtFrameStart)
                    settings.ClosePanel();
                bool enterEdge = (k?.enterKey.wasPressedThisFrame ?? false) || (k?.numpadEnterKey.wasPressedThisFrame ?? false);
                bool southEdge = pad?.buttonSouth.wasPressedThisFrame ?? false;
                if (!serverChosen)
                {
                    // Stick or held d-pad, the same repeat as the pilot menu.
                    serverInput.Navigate(MenuPad.Up, MenuPad.Down);
                    if (serverInput.PollConfirm(Time.frameCount, true, busy, settingsAtFrameStart, enterEdge, southEdge))
                        ConfirmServerDraft();
                    return;
                }
                if (
                    (focused || SmokeMode)
                    && !appPaused
                    && !settingsAtFrameStart
                    && !busy
                    && !serverInput.Consumed(Time.frameCount)
                    && GUIUtility.hotControl == 0
                    && (enterEdge || (flightInput.PadInputReady && southEdge))
                )
                {
                    string focusedControl = GUI.GetNameOfFocusedControl();
                    bool nonFieldFocus = focusedControl == "accountChangeServer"
                        || focusedControl == "accountRemember"
                        || focusedControl == "accountForget"
                        || focusedControl.StartsWith("accountTab", StringComparison.Ordinal);
                    if (serverChosen && !nonFieldFocus)
                    {
                        // Linking and unlinking require the explicit confirmation button.
                        if (accounts.Current == NativeAccountUI.Form.SignIn ||
                            (accounts.Current == NativeAccountUI.Form.Discord && accounts.Discord == NativeAccountUI.DiscordStep.Start)) SignIn();
                        else if (accounts.Current == NativeAccountUI.Form.Signup) SignUp();
                    }
                }
                return;
                    }

        readonly NativeServerChoiceInput serverInput = new NativeServerChoiceInput();

        void ConfirmServerDraft()
        {
            if (NativeServerChoiceInput.TryResolve(serverDraft, out var resolved))
            {
                // Never reuse an old account name, secret, transport or cookie jar
                // across selected server roots. Settings retain only the address.
                session?.Dispose(); session = null;
                endpoint = resolved;
                serverDraft = endpoint;
                password = user = accounts.User = accounts.PilotName = "";
                accounts.RememberedUser = "";
                accounts.Remember = false;
                accounts.ClearSecrets();
                accounts.Switch(NativeAccountUI.Form.SignIn);
                accounts.ArmRestore();
                GUIUtility.keyboardControl = 0;
                PlayerPrefs.SetString(ServerSetting, endpoint);
                PlayerPrefs.Save();
                serverChosen = true;
            }
            else accounts.Message = ServerEndpoint.Requirement;
        }

        // Styles for the signed-out account screen, from login.html tokens. Built once, in OnGUI.
        Texture2D accountBackdrop,
            accountTabLine,
            accountTabIdleLine,
            accountSolid,
            accountSubmitHoverBg,
            accountFieldBg,
            accountFieldFocusBg,
            accountFieldInvalidBg,
            accountButtonBg,
            accountButtonHoverBg,
            accountToggleOffBg,
            accountToggleOffHoverBg,
            accountToggleOnBg,
            accountToggleOnHoverBg,
            accountScrollClearBg,
            accountScrollThumbBg;
        GUIStyle accountTitleStyle,
            accountSubStyle,
            accountTabStyle,
            accountTabSelectedStyle,
            accountSubmitStyle,
            accountSecondaryButtonStyle,
            accountFieldStyle,
            accountInvalidFieldStyle,
            accountLabelStyle,
            accountHintStyle,
            accountErrorStyle,
            accountToggleBoxStyle,
            accountToggleLabelStyle,
            accountScrollBarStyle,
            accountScrollThumbStyle,
            accountScrollArrowStyle;
        int accountThemeRevision = -1;
        static Color AccountBg => NativeUiTheme.Backdrop;
        static Color AccountInk => NativeUiTheme.Ink;
        static Color AccountBright => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Color.white
            : NativeUiTheme.InkBright;
        static Color AccountDim => NativeUiTheme.InkDim;
        static Color AccountEnemy => NativeUiTheme.Danger;
        static Color AccountLine => NativeUiTheme.Border;
        static Color AccountFieldFill => NativeUiTheme.InputBg;
        static Color AccountToggleFill => NativeUiTheme.InputBg;
        static Color AccountSecondaryFill => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? NativeUiTheme.FromHex(0x1b1033)
            : NativeUiTheme.SurfaceCard;
        static Color AccountSecondaryHoverFill => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? NativeUiTheme.FromHex(0x2a184c)
            : NativeUiTheme.SurfaceHover;
        static Color AccountSecondaryBorder => NativeUiTheme.Border;
        static Color AccountSecondaryHoverBorder => NativeUiTheme.BorderStrong;
        static Color AccountOnTeal => NativeUiTheme.AccentInk;

        static void DestroyAccountTexture(ref Texture2D texture)
        {
            if (texture != null)
            {
                UnityEngine.Object.Destroy(texture);
                texture = null;
            }
        }

        void DestroyAccountTextures()
        {
            DestroyAccountTexture(ref accountBackdrop);
            DestroyAccountTexture(ref accountTabLine);
            DestroyAccountTexture(ref accountTabIdleLine);
            DestroyAccountTexture(ref accountSolid);
            DestroyAccountTexture(ref accountSubmitHoverBg);
            DestroyAccountTexture(ref accountFieldBg);
            DestroyAccountTexture(ref accountFieldFocusBg);
            DestroyAccountTexture(ref accountFieldInvalidBg);
            DestroyAccountTexture(ref accountButtonBg);
            DestroyAccountTexture(ref accountButtonHoverBg);
            DestroyAccountTexture(ref accountToggleOffBg);
            DestroyAccountTexture(ref accountToggleOffHoverBg);
            DestroyAccountTexture(ref accountToggleOnBg);
            DestroyAccountTexture(ref accountToggleOnHoverBg);
            DestroyAccountTexture(ref accountScrollClearBg);
            DestroyAccountTexture(ref accountScrollThumbBg);
        }

        void EnsureAccountStyles()
        {
            int rev = NativeUiTheme.Revision;
            if (accountThemeRevision == rev
                && accountSubmitStyle != null
                && accountBackdrop != null
                && accountSolid != null
                && accountSubmitHoverBg != null
                && accountTabLine != null
                && accountTabIdleLine != null
                && accountFieldBg != null
                && accountFieldFocusBg != null
                && accountFieldInvalidBg != null
                && accountButtonBg != null
                && accountButtonHoverBg != null
                && accountToggleOffBg != null
                && accountToggleOffHoverBg != null
                && accountToggleOnBg != null
                && accountToggleOnHoverBg != null
                && accountScrollClearBg != null
                && accountScrollThumbBg != null)
                return;
            DestroyAccountTextures();
            accountThemeRevision = rev;
            Color accent = NativeUiTheme.Accent;
            Color accentHover = NativeUiTheme.AccentHover;
            Color inkBright = NativeUiTheme.InkBright;
            accountBackdrop = BuildAccountBackdrop();
            accountSolid = BuildAccountTexture(4, 4, accent, 4);
            accountSubmitHoverBg = BuildAccountTexture(4, 4, accentHover, 4);
            accountTabLine = BuildAccountTexture(4, 4, accent, 2);
            accountTabIdleLine = BuildAccountTexture(4, 4, AccountLine, 1);
            accountFieldBg = BuildAccountFramedTexture(AccountFieldFill, AccountLine);
            accountFieldFocusBg = BuildAccountFramedTexture(AccountFieldFill, accent);
            accountFieldInvalidBg = BuildAccountFramedTexture(AccountFieldFill, AccountEnemy);
            accountButtonBg = BuildAccountFramedTexture(AccountSecondaryFill, AccountSecondaryBorder);
            accountButtonHoverBg = BuildAccountFramedTexture(AccountSecondaryHoverFill, AccountSecondaryHoverBorder);
            accountToggleOffBg = BuildAccountCheckboxTexture(AccountToggleFill, AccountLine, false);
            accountToggleOffHoverBg = BuildAccountCheckboxTexture(AccountToggleFill, AccountSecondaryHoverBorder, false);
            accountToggleOnBg = BuildAccountCheckboxTexture(accent, accent, true);
            accountToggleOnHoverBg = BuildAccountCheckboxTexture(accentHover, inkBright, true);
            accountScrollClearBg = BuildAccountTexture(4, 4, Color.clear, 0);
            accountScrollThumbBg = BuildAccountTexture(8, 8, NativeUiTheme.ScrollThumb, 8);

            accountTitleStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label) { fontSize = 34, richText = true, margin = new RectOffset(0, 0, 0, 4) },
                NativeFonts.Face.OxaniumExtraBold);
            accountTitleStyle.normal.textColor = inkBright;

            accountSubStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, margin = new RectOffset(0, 0, 0, 12) },
                NativeFonts.Face.ChakraRegular);
            accountSubStyle.normal.textColor = AccountDim;

            accountTabStyle = AccountTab(false);
            accountTabSelectedStyle = AccountTab(true);

            accountSubmitStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.button) { fontSize = 16, stretchWidth = true, padding = new RectOffset(0, 0, 11, 11) },
                NativeFonts.Face.OxaniumExtraBold);
            accountSubmitStyle.normal.background = accountSubmitStyle.focused.background = accountSolid;
            accountSubmitStyle.hover.background = accountSubmitStyle.active.background = accountSubmitHoverBg;
            foreach (var state in new[] { accountSubmitStyle.normal, accountSubmitStyle.hover, accountSubmitStyle.active, accountSubmitStyle.focused })
                state.textColor = AccountOnTeal;

            accountSecondaryButtonStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.button)
                {
                    fontSize = 14,
                    fixedHeight = 36,
                    stretchWidth = true,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(12, 12, 6, 6),
                    margin = new RectOffset(0, 0, 4, 6),
                    border = new RectOffset(1, 1, 1, 1),
                },
                NativeFonts.Face.ChakraSemiBold);
            accountSecondaryButtonStyle.normal.background = accountSecondaryButtonStyle.focused.background = accountButtonBg;
            accountSecondaryButtonStyle.normal.textColor = accountSecondaryButtonStyle.focused.textColor = AccountInk;
            accountSecondaryButtonStyle.hover.background = accountSecondaryButtonStyle.active.background = accountButtonHoverBg;
            accountSecondaryButtonStyle.hover.textColor = accountSecondaryButtonStyle.active.textColor = AccountBright;

            accountFieldStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.textField)
                {
                    fontSize = 16,
                    fixedHeight = 36,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(10, 10, 6, 6),
                    margin = new RectOffset(0, 0, 1, 2),
                    border = new RectOffset(1, 1, 1, 1),
                },
                NativeFonts.Face.ChakraRegular);
            foreach (var state in new[] { accountFieldStyle.normal, accountFieldStyle.hover, accountFieldStyle.active })
            {
                state.background = accountFieldBg;
                state.textColor = AccountInk;
            }
            foreach (var state in new[] { accountFieldStyle.focused, accountFieldStyle.onFocused })
            {
                state.background = accountFieldFocusBg;
                state.textColor = AccountInk;
            }

            accountInvalidFieldStyle = new GUIStyle(accountFieldStyle);
            foreach (var state in new[] { accountInvalidFieldStyle.normal, accountInvalidFieldStyle.hover, accountInvalidFieldStyle.active, accountInvalidFieldStyle.focused, accountInvalidFieldStyle.onFocused })
            {
                state.background = accountFieldInvalidBg;
                state.textColor = AccountInk;
            }

            accountLabelStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    richText = false,
                    wordWrap = true,
                    margin = new RectOffset(0, 0, 6, 2),
                    padding = new RectOffset(0, 0, 1, 1),
                },
                NativeFonts.Face.ChakraRegular);
            accountLabelStyle.normal.textColor = AccountDim;

            accountHintStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    wordWrap = true,
                    margin = new RectOffset(0, 0, 1, 3),
                    padding = new RectOffset(0, 0, 1, 1),
                },
                NativeFonts.Face.ChakraRegular);
            accountHintStyle.normal.textColor = AccountDim;

            accountErrorStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    wordWrap = true,
                    margin = new RectOffset(0, 0, 4, 2),
                    padding = new RectOffset(0, 0, 1, 1),
                },
                NativeFonts.Face.ChakraRegular);
            accountErrorStyle.normal.textColor = AccountEnemy;

            accountToggleBoxStyle = new GUIStyle(GUI.skin.toggle)
            {
                fixedWidth = 18,
                fixedHeight = 18,
                stretchWidth = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 8, 2, 2),
                border = new RectOffset(0, 0, 0, 0),
            };
            accountToggleBoxStyle.normal.background = accountToggleBoxStyle.focused.background = accountToggleOffBg;
            accountToggleBoxStyle.hover.background = accountToggleBoxStyle.active.background = accountToggleOffHoverBg;
            accountToggleBoxStyle.onNormal.background = accountToggleBoxStyle.onFocused.background = accountToggleOnBg;
            accountToggleBoxStyle.onHover.background = accountToggleBoxStyle.onActive.background = accountToggleOnHoverBg;

            accountToggleLabelStyle = NativeFonts.Apply(
                new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fixedHeight = 22,
                    stretchWidth = false,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 4, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                },
                NativeFonts.Face.ChakraRegular);
            accountToggleLabelStyle.normal.textColor = accountToggleLabelStyle.focused.textColor = AccountInk;
            accountToggleLabelStyle.hover.textColor = accountToggleLabelStyle.active.textColor = AccountBright;

            accountScrollBarStyle = new GUIStyle { name = "verticalscrollbar", fixedWidth = 6 };
            accountScrollBarStyle.normal.background = accountScrollClearBg;
            accountScrollThumbStyle = new GUIStyle { name = "verticalscrollbarthumb", fixedWidth = 6 };
            accountScrollThumbStyle.normal.background = accountScrollThumbBg;
            accountScrollArrowStyle = new GUIStyle { fixedHeight = 0, fixedWidth = 0 };

            accounts.TabStyle = accountTabStyle;
            accounts.TabSelectedStyle = accountTabSelectedStyle;
            accounts.SubmitStyle = accountSubmitStyle;
            accounts.SecondaryButtonStyle = accountSecondaryButtonStyle;
            accounts.FieldStyle = accountFieldStyle;
            accounts.InvalidFieldStyle = accountInvalidFieldStyle;
            accounts.LabelStyle = accountLabelStyle;
            accounts.HintStyle = accountHintStyle;
            accounts.ErrorStyle = accountErrorStyle;
            accounts.ToggleBoxStyle = accountToggleBoxStyle;
            accounts.ToggleLabelStyle = accountToggleLabelStyle;
        }

        static Texture2D BuildAccountFramedTexture(Color fill, Color border)
        {
            const int size = 8;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, x == 0 || x == size - 1 || y == 0 || y == size - 1 ? border : fill);
            texture.Apply();
            return texture;
        }

        static Texture2D BuildAccountCheckboxTexture(Color fill, Color border, bool checkedMark)
        {
            const int size = 18;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    texture.SetPixel(x, y, x == 0 || x == size - 1 || y == 0 || y == size - 1 ? border : fill);
            if (checkedMark)
            {
                for (int x = 4; x <= 7; x++)
                {
                    int y = 12 - x;
                    texture.SetPixel(x, y, AccountOnTeal);
                    texture.SetPixel(x, y + 1, AccountOnTeal);
                }
                for (int x = 7; x <= 13; x++)
                {
                    int y = 5 + (x - 7) * 7 / 6;
                    texture.SetPixel(x, y, AccountOnTeal);
                    texture.SetPixel(x, y + 1, AccountOnTeal);
                }
            }
            texture.Apply();
            return texture;
        }

        GUIStyle AccountTab(bool selected)
        {
            var style = NativeFonts.Apply(
                new GUIStyle(GUI.skin.button) { fontSize = 15, stretchWidth = true, padding = new RectOffset(4, 4, 8, 8) },
                NativeFonts.Face.OxaniumSemiBold);
            style.border = new RectOffset(1, 1, 1, 2);
            foreach (var state in new[] { style.normal, style.hover, style.active, style.focused })
            {
                state.background = selected ? accountTabLine : accountTabIdleLine;
                state.textColor = selected ? AccountInk : AccountDim;
            }
            if (!selected)
                style.hover.textColor = style.active.textColor = AccountInk;
            return style;
        }

        static Texture2D BuildAccountTexture(int width, int height, Color color, int bottomRows)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) // row 0 is the bottom edge
                    texture.SetPixel(x, y, y < bottomRows ? color : new Color(color.r, color.g, color.b, 0f));
            texture.Apply();
            return texture;
        }

        // Approximates CSS radial-gradient(1200px 700px at 70% 20%, #0f1a2a 0, #070a12 60%) on the
        // normalised screen: radii are 60% of width and 65% of height, not the CSS pixel radii.
        static Texture2D BuildAccountBackdrop()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            bool synthwave = NativeUiTheme.Preset == NativeUiThemePreset.Synthwave;
            Color cosmicViolet = synthwave
                ? new Color(31 / 255f, 14 / 255f, 61 / 255f) // #1f0e3d
                : Color.Lerp(NativeUiTheme.SurfaceHi, NativeUiTheme.BorderStrong, 0.18f);
            Color magentaBloom = synthwave
                ? new Color(58 / 255f, 16 / 255f, 64 / 255f) // #3a1040
                : Color.Lerp(NativeUiTheme.SurfaceSelected, NativeUiTheme.Accent, 0.22f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + .5f) / size;
                    float fromTop = 1f - (y + .5f) / size;
                    float dx = (u - .7f) / .6f, dy = (fromTop - .2f) / .65f;
                    float t = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / .6f);
                    Color baseCol = Color.Lerp(cosmicViolet, AccountBg, t);
                    float mx = (u - .15f) / .55f, my = (fromTop - .85f) / .55f;
                    float mt = 1f - Mathf.Clamp01(Mathf.Sqrt(mx * mx + my * my));
                    texture.SetPixel(x, y, Color.Lerp(baseCol, magentaBloom, mt * mt * .45f));
                }
            texture.Apply();
            return texture;
        }

        void DrawSignedOutAccounts()
        {
                EnsureAccountStyles();
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), accountBackdrop, ScaleMode.StretchToFill);
                var bounds = NativePanelLayout.Account(Screen.width, Screen.height);
                float panelWidth = Mathf.Min(400f, bounds.Width);
                bool expandSignup = serverChosen && (accounts.Current == NativeAccountUI.Form.Signup || accounts.Current == NativeAccountUI.Form.Discord);
                float panelHeight = expandSignup
                    ? Mathf.Min(700f, Mathf.Max(bounds.Height, Screen.height - 24f))
                    : bounds.Height;
                float panelY = expandSignup
                    ? Mathf.Max(12f, (Screen.height - panelHeight) * 0.5f)
                    : bounds.Y;
                var panel = new Rect(bounds.X + (bounds.Width - panelWidth) / 2f, panelY, panelWidth, panelHeight);
                Panel(panel);
                if (Event.current.type == EventType.Repaint)
                {
                    GUI.color = AccountLine;
                    GUI.DrawTexture(new Rect(panel.x, panel.y + 2, 1, panel.height - 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(panel.xMax - 1, panel.y + 2, 1, panel.height - 2), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(panel.x, panel.yMax - 1, panel.width, 1), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
                var content = new Rect(panel.x + 28, panel.y + 24, panel.width - 56, panel.height - 48);
                GUILayout.BeginArea(content);
                GUILayout.Label("Q U B <color=" + NativeUiTheme.Hex(NativeUiTheme.Accent) + ">3</color>", accountTitleStyle);
                GUILayout.Label("Sign in to QUB3. Your pilot, credits, skills and vault sync to the live server.", accountSubStyle);
                if (!serverChosen)
                {
                    GUILayout.Label("Choose the server root before signing in.", small);
                    GUILayout.Label("Use https://host/; plain http:// is allowed only on this computer.", small);
                    GUI.enabled = !busy;
                    GUI.SetNextControlName(NativeServerChoiceInput.FieldName);
                    serverDraft = GUILayout.TextField(serverDraft, NativeFonts.ForText(accountFieldStyle, serverDraft));
                    GUI.SetNextControlName(NativeServerChoiceInput.ConfirmName);
                    if (GUILayout.Button("USE THIS SERVER", accountSecondaryButtonStyle))
                        ConfirmServerDraft();
                    if (serverInput.TakeFocusRequest() || string.IsNullOrEmpty(GUI.GetNameOfFocusedControl()))
                        GUI.FocusControl(serverInput.FocusName);
                    GUI.enabled = true;
                    if (!string.IsNullOrEmpty(accounts.Message))
                        GUILayout.Label(accounts.Message, NativeFonts.ForText(accountErrorStyle, accounts.Message));
                }
                else
                {
                    if (allowServerSwitch)
                    {
                        string serverLine = "Server: " + endpoint;
                        GUILayout.Label(serverLine, NativeFonts.ForText(small, serverLine));
                        GUI.enabled = !busy;
                        GUI.SetNextControlName("accountChangeServer");
                        if (GUILayout.Button("CHANGE SERVER", accountSecondaryButtonStyle))
                        {
                            // No sign-out shortcut while a game exists; this is signed-out UI only.
                            session?.Dispose(); session = null;
                            serverChosen = false;
                            password = user = accounts.User = accounts.PilotName = "";
                            accounts.RememberedUser = "";
                            accounts.Remember = false;
                            accounts.ClearSecrets();
                            accounts.Switch(NativeAccountUI.Form.SignIn);
                            GUIUtility.keyboardControl = 0;
                        }
                        GUI.enabled = true;
                    }
                    if (serverChosen)
                    {
                        var priorThumb = GUI.skin.verticalScrollbarThumb;
                        var priorUp = GUI.skin.verticalScrollbarUpButton;
                        var priorDown = GUI.skin.verticalScrollbarDownButton;
                        GUI.skin.verticalScrollbarThumb = accountScrollThumbStyle;
                        GUI.skin.verticalScrollbarUpButton = accountScrollArrowStyle;
                        GUI.skin.verticalScrollbarDownButton = accountScrollArrowStyle;
                        try
                        {
                            accountScroll = GUILayout.BeginScrollView(accountScroll, false, false, GUIStyle.none, accountScrollBarStyle);
                            accounts.DiscordAvailable = endpoint == ServerEndpoint.OfficialServer;
                            accounts.Draw(busy, form =>
                            {
                                if (form == NativeAccountUI.Form.Signup) SignUp();
                                else if (form == NativeAccountUI.Form.SignIn || form == NativeAccountUI.Form.Discord) SignIn();
                            });
                            if (accounts.Current == NativeAccountUI.Form.SignIn)
                                GUILayout.Label("Forgot your password? Ask Yanni for a temporary one.", accountHintStyle);
                            if (accounts.DiscordAvailable && (accounts.Current == NativeAccountUI.Form.SignIn || accounts.Current == NativeAccountUI.Form.Discord))
                            {
                                bool sharing = PlayerPrefs.GetInt("QUB3.DiscordActivity", 0) != 0;
                                bool requested = GUILayout.Toggle(sharing, " Show my sector on Discord");
                                if (requested != sharing)
                                {
                                    PlayerPrefs.SetInt("QUB3.DiscordActivity", requested ? 1 : 0);
                                    PlayerPrefs.Save();
                                }
                            }
                            GUILayout.EndScrollView();
                        }
                        finally
                        {
                            GUI.skin.verticalScrollbarThumb = priorThumb;
                            GUI.skin.verticalScrollbarUpButton = priorUp;
                            GUI.skin.verticalScrollbarDownButton = priorDown;
                        }
                    }
                }
                GUILayout.EndArea();
                return;
                    }
    }
}
