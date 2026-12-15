using System;
using System.Collections.Generic;
using System.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // IMGUI text fields are native Unity controls; no browser view, network transport or synthetic presence.
    public sealed class NativeSocialPanel : MonoBehaviour
    {
        NativeApp app;
        bool open, chatEntry, boardHeld, chatDirect, callsignFocused, joinCodeFocused, chatEntryFocused, clearChatFocus, lastBlocked;
        NativeFlightInput lastInput;
        string message = "", joinCode = "";
        Vector2 scroll, outerScroll;
        GUIStyle plain, heading, button, field, chatInputStyle, chatHintStyle, chatSendStyle,
            inviteStyle, partyHeadStyle, partyRowStyle;
        readonly GUIContent measureContent = new GUIContent();
        readonly List<(string text, GUIStyle style, float height)> partyRows =
            new List<(string, GUIStyle, float)>();
        int pendingReveal = -1;
        float outerViewport, outerContentHeight;
        int capturedGeneration = -1, selected, codeLetter, themeRevision = -1;
        readonly NativeDuelToast duelToast = new NativeDuelToast();
        Game hookedGame;
        string callsignEdit, acceptedInviteCode;
        double acceptedInviteUntil;
        static Texture2D fieldIdleTex, fieldFocusTex;
        static int texThemeRevision = -1;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public bool OwnsInput => open;
        public bool BoardHeld => boardHeld;
        public void Attach(NativeApp host) { app = host; }
        bool HasPendingInvite(NativeSocial social) =>
            social != null && social.InvitationCode != null
            && !(social.InvitationCode == acceptedInviteCode && Math.Abs(social.InvitationUntil - acceptedInviteUntil) < 0.001);
        bool AcceptInvitation(Game game, double now)
        {
            if (game == null || !HasPendingInvite(game.Social)) return false;
            string code = game.Social.InvitationCode;
            string from = game.Social.InvitationFrom;
            double until = game.Social.InvitationUntil;
            if (!game.SendSocial("pjoin", code)) return false;
            acceptedInviteCode = code;
            acceptedInviteUntil = until;
            game.Social.AddSystem("Joined " + from + "'s party.", now);
            return true;
        }
        static bool SubmitKey(string control)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter)
                || GUI.GetNameOfFocusedControl() != control) return false;
            e.Use();
            GUIUtility.keyboardControl = 0;
            return true;
        }
        // Server `note` replies (party/duel refusals, invite-sent) become system chat lines like browser notice().
        void OnNote(string msg, bool loss, bool match, double frameSeconds)
        {
            if (!loss && DuelPresentation.IsSocialNote(msg)) hookedGame?.Social.AddSystem(msg, Time.unscaledTimeAsDouble);
        }
        void Update()
        {
            var g = app?.CurrentGame;
            if (!ReferenceEquals(g, hookedGame))
            {
                if (hookedGame != null) hookedGame.NoticeAccepted -= OnNote;
                hookedGame = g;
                if (g != null) g.NoticeAccepted += OnNote;
            }
        }
        void OnDestroy() { if (hookedGame != null) hookedGame.NoticeAccepted -= OnNote; }
        void Close() { open = chatEntry = boardHeld = chatDirect = callsignFocused = joinCodeFocused = chatEntryFocused = clearChatFocus = false; message = joinCode = ""; callsignEdit = null; selected = 0; pendingReveal = -1; outerScroll = scroll = Vector2.zero; }
        void JoinByCode(Game game)
        {
            string clean = System.Text.RegularExpressions.Regex.Replace(joinCode.ToUpperInvariant(), "[^A-Z0-9]", "");
            if (clean.Length != 5)
            {
                game.Social.AddSystem("Party codes are 5 letters and numbers.", Time.unscaledTimeAsDouble);
                return;
            }
            joinCode = clean;
            game.SendSocial("pjoin", clean);
        }
        public void OpenFullPanel()
        {
            var game = app?.CurrentGame;
            if (game == null || game.Fatal || !game.Welcomed || !game.Session.Connected
                || !game.Social.Supported || game.Generation != game.Session.Generation)
                return;
            open = true;
            chatDirect = false;
            chatEntry = false;
            boardHeld = false;
            selected = 0;
            pendingReveal = -1;
            outerScroll = scroll = Vector2.zero;
        }
        public void Retire() { Close(); capturedGeneration = -1; acceptedInviteCode = null; acceptedInviteUntil = 0; }

        // Called after Game.Pump, before flight/menu key dispatch. The opening/closing frame is neutral.
        public bool Capture(Game game, bool blocked, Keyboard keyboard, Gamepad pad, double now,
            NativeFlightInput input)
        {
            lastBlocked = blocked;
            if (game == null || game.Fatal || !game.Welcomed || !game.Session.Connected
                || !game.Social.Supported || game.Generation != game.Session.Generation || blocked)
            {
                bool wasOpen = open;
                Close(); capturedGeneration = -1;
                return wasOpen;
            }
            lastInput = input;
            string acceptHint = input.Options.BindingHint("accept", false);
            game.Social.AcceptKey = string.IsNullOrEmpty(acceptHint) ? "U" : acceptHint;
            if (capturedGeneration != game.Generation) { Close(); capturedGeneration = game.Generation; }
            game.Social.Expire(now);
            if (game.Social.InvitationCode == null) { acceptedInviteCode = null; acceptedInviteUntil = 0; }
            if (duelToast.Update(game, keyboard, app.IsOverlayOpen || open, now)) return true;
            // Tab / View is the original held scoreboard action. The native-only
            // social panel remains a SEPARATE optional menu+LB shortcut.
            boardHeld = !open && !app.IsOverlayOpen && game.Playing && app.FlightControlsReady
                && (input.Held("board", keyboard, Mouse.current) || input.PadHeld("board", pad));
            bool toggle = app.MenuOpenForSocial && (pad?.leftShoulder.wasPressedThisFrame ?? false);
            bool enter = (keyboard?.enterKey.wasPressedThisFrame ?? false)
                || (keyboard?.numpadEnterKey.wasPressedThisFrame ?? false);
            bool escape = keyboard?.escapeKey.wasPressedThisFrame ?? false;
            bool accept = pad?.buttonSouth.wasPressedThisFrame ?? false;
            if (!open && toggle) { open = true; pendingReveal = -1; return true; }
            // Original U accepts only an unexpired server invitation; the server still owns membership.
            if (!open && (input.Pressed("accept", keyboard, Mouse.current)
                || input.PadPressed("accept", pad)) && !app.MenuOpenForSocial
                && app.FlightControlsReady && game.LocalAlive && HasPendingInvite(game.Social))
            {
                AcceptInvitation(game, now);
                return true; // do not reinterpret this input as flight intent
            }
            // Original Enter opens chat directly from admitted flight, not Tab then Enter.
            if (!open && (input.Pressed("chat", keyboard, Mouse.current)
                || input.PadPressed("chat", pad))
                && !app.MenuOpenForSocial && app.FlightControlsReady && game.LocalAlive
                && game.Playing && !game.Social.ChatDisabled)
            {
                open = chatEntry = chatDirect = true;
                pendingReveal = -1;
                return true; // neutralize the opening edge before menu, gun and flight input
            }
            if (!open && (input.Pressed("invite", keyboard, Mouse.current)
                || input.PadPressed("invite", pad)) && !app.MenuOpenForSocial
                && app.FlightControlsReady && game.LocalAlive && game.Playing && game.Sector == "hub")
            {
                int aimed = AimedAvailablePilot(game, now);
                if (aimed > 0) game.SendSocial("pinvite", pilotId: aimed);
                else game.Social.AddSystem("Aim at a pilot to invite them to your party.", now);
                return true; // do not let the mapped invite key also fly/fire
            }
            if (!open) return false;
            if (escape || (toggle && !chatEntry) || (pad?.buttonEast.wasPressedThisFrame ?? false)) { Close(); return true; }
            if ((chatEntry && (enter || accept)) || (chatEntryFocused && enter))
            {
                if (game.Playing && !game.Social.ChatDisabled && message.Trim().Length > 0) game.SendSocial("chat", message);
                message = ""; chatEntry = false; chatEntryFocused = false;
                if (chatDirect) Close(); // flight chat is a one-line entry, not the full panel
                else clearChatFocus = true;
            }
            else if (!chatEntry)
            {
                // Dynamic list contains ONLY accepted server presence and current-generation facts.
                var actions = Actions(game);
                if (selected >= actions.Count) selected = actions.Count - 1;
                // Stick or held d-pad, the same repeat as the pilot menu.
                var move = app.MenuPad;
                if (move.Up)
                { selected = (selected + actions.Count - 1) % actions.Count; pendingReveal = selected; }
                if (move.Down)
                { selected = (selected + 1) % actions.Count; pendingReveal = selected; }
                if (move.Left) codeLetter = (codeLetter + Alphabet.Length - 1) % Alphabet.Length;
                if (move.Right) codeLetter = (codeLetter + 1) % Alphabet.Length;
                if ((pad?.buttonWest.wasPressedThisFrame ?? false) && joinCode.Length < 5) joinCode += Alphabet[codeLetter];
                if ((pad?.buttonNorth.wasPressedThisFrame ?? false) && joinCode.Length > 0) joinCode = joinCode.Substring(0, joinCode.Length - 1);
                if (accept) Act(game, actions[selected]);
                else if (enter && !callsignFocused && !joinCodeFocused && game.Playing && !game.Social.ChatDisabled) chatEntry = true;
            }
            return true;
        }

        // The original crosshair cone/fallback is evaluated only against accepted
        // current actors corroborated by server Hub presence; never a nearest
        // arbitrary actor, enemy-only target lock or made-up PID conversion.
        static int AimedAvailablePilot(Game game, double now)
        {
            if (!game.World.Ready || game.Generation != game.Session.Generation
                || !game.Ships.TryGetValue(game.You, out var own)
                || !game.IsAdmittedOwnActor(own)) return 0;
            var candidates = new List<SocialAimPilot>();
            foreach (var ship in game.Ships.Values.OrderBy(s => s.AdmissionOrder))
            {
                if (ship.Id <= 0 || ship.Id == game.You || ship.Human != true || ship.Hidden
                    || ship.ScopeGeneration != game.Generation || ship.ScopeWorldEpoch != game.WorldEpoch
                    || ship.ScopeMid != game.MatchMid || ship.ScopeSpawn < 0 || ship.Samples.Count == 0
                    || !ship.SnapshotFlags.HasValue || (ship.SnapshotFlags.Value & 1) == 0
                    || ship.Samples[ship.Samples.Count - 1].ScopeSpawn != ship.ScopeSpawn) continue;
                var pose = ship.Pose(now);
                if (pose == null || !pose.Alive) continue;
                bool present = false;
                foreach (var pilot in game.Social.HubPilots)
                    if (pilot.Id == ship.Id && pilot.Available) { present = true; break; }
                if (!present) continue;
                candidates.Add(new SocialAimPilot { Id = ship.Id, Position = pose.P,
                    Human = true, Alive = true, Present = true, Scoped = true });
            }
            return NativeSocialAim.Pick(game.Predictor.State.Position,
                game.Predictor.State.Rotation.Rotate(new V3(0, 0, -1)), candidates);
        }

        // Index 0 is always a safe no-op when chat is unavailable; no invented invite targets.
        List<string> Actions(Game game)
        {
            var actions = new List<string> { game.Playing && !game.Social.ChatDisabled ? "CHAT" : "SOCIAL" };
            actions.Add(game.Social.Code == null ? "CREATE" : "LEAVE");
            if (game.Social.Code == null) actions.Add("JOIN CODE");
            if (HasPendingInvite(game.Social)) actions.Add("ACCEPT INVITE");
            if (game.Playing && game.Sector == "hub")
                foreach (var pilot in game.Social.HubPilots)
                    if (pilot.Available) actions.Add("INVITE " + pilot.Name + " #" + pilot.Id);
            return actions;
        }
        void Act(Game game, string action)
        {
            if (action == "CHAT") chatEntry = true;
            else if (action == "CREATE") game.SendSocial("pcreate");
            else if (action == "LEAVE") game.SendSocial("pleave");
            else if (action == "JOIN CODE") JoinByCode(game);
            else if (action == "ACCEPT INVITE") AcceptInvitation(game, Time.unscaledTimeAsDouble);
            else if (action.StartsWith("INVITE ", StringComparison.Ordinal))
            {
                int split = action.LastIndexOf('#');
                if (split >= 0 && int.TryParse(action.Substring(split + 1), out int id))
                    game.SendSocial("pinvite", pilotId: id);
            }
        }

        // Browser #cs rename. The native protocol admits only `pname` (not the browser `name`), which the
        // server accepts for named accounts too; the reply arrives as accepted pname + prof frames.
        void DrawCallsign(Game game)
        {
            if (!game.NameSupported || game.NameRequired || game.NamePending || !game.Welcomed || game.Fatal) return;
            string current = game.Callsign ?? "";
            if (callsignEdit == null) callsignEdit = current;
            bool submit = SubmitKey("socialCallsign");
            GUILayout.BeginHorizontal();
            GUILayout.Label("Callsign", NativeMenuSkin.Note, GUILayout.Width(70));
            GUI.SetNextControlName("socialCallsign");
            callsignEdit = GUILayout.TextField(callsignEdit, 16, NativeFonts.ForText(field, callsignEdit));
            string clean = DuelPresentation.SanitizeCallsign(callsignEdit);
            bool canRename = clean != null && clean != current;
            bool en = GUI.enabled; GUI.enabled = en && canRename;
            bool clicked = GUILayout.Button("RENAME", NativeMenuSkin.Button(false), GUILayout.Width(90));
            GUI.enabled = en;
            GUILayout.EndHorizontal();
            if ((clicked || submit) && canRename)
            {
                game.Session.Send(new Newtonsoft.Json.Linq.JObject { ["t"] = "pname", ["callsign"] = clean });
                game.Social.AddSystem("Callsign change requested: " + clean, Time.unscaledTimeAsDouble);
            }
        }

        static Texture2D MakeFrame(Color fill, Color border)
        {
            const int size = 8;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, x == 0 || x == size - 1 || y == 0 || y == size - 1 ? border : fill);
            tex.Apply();
            return tex;
        }
        static GUIStyle TextStyle(GUIStyle baseStyle, string text)
        {
            GUIStyle resolved = NativeFonts.ForText(baseStyle, text);
            if (!ReferenceEquals(resolved, baseStyle))
            {
                resolved.fontSize = baseStyle.fontSize;
                resolved.normal.textColor = baseStyle.normal.textColor;
                resolved.alignment = baseStyle.alignment;
                resolved.wordWrap = baseStyle.wordWrap;
                resolved.clipping = baseStyle.clipping;
                resolved.padding = baseStyle.padding;
                resolved.margin = baseStyle.margin;
            }
            return resolved;
        }
        static Color OverlayCardFill => NativeUiTheme.WithAlpha(NativeUiTheme.Surface, 0.86f);
        static Color OverlayCardBorder => NativeUiTheme.Border;
        static void DrawOverlayCard(Rect box, float scale)
        {
            float b = Mathf.Max(1f, Mathf.Round(scale));
            NativeMenuSkin.Fill(box, OverlayCardFill);
            NativeMenuSkin.Fill(new Rect(box.x, box.y, box.width, b), OverlayCardBorder);
            NativeMenuSkin.Fill(new Rect(box.x, box.yMax - b, box.width, b), OverlayCardBorder);
            NativeMenuSkin.Fill(new Rect(box.x, box.y + b, b, Mathf.Max(0f, box.height - 2f * b)), OverlayCardBorder);
            NativeMenuSkin.Fill(new Rect(box.xMax - b, box.y + b, b, Mathf.Max(0f, box.height - 2f * b)), OverlayCardBorder);
        }
        bool FirstOutingVisible(Game game, bool cockpit)
        {
            if (cockpit || game == null || app == null) return false;
            var card = FirstOutingGuide.Current(game, app.InputCardHint("thrUp"),
                app.InputCardHint("boost"), app.InputCardHint("mode"));
            bool fishing = game.Fishing.Phase.Snapshot != null
                && game.Fishing.Phase.Snapshot.Phase != Qub3.Native.FishingPolicy.FishingPhase.Ended;
            bool racing = game.RaceSupported && game.Race.Running;
            return FirstOutingGuide.Visible(card, game.Station.GuideProfile, game.Sector,
                true, fishing, racing, false);
        }
        void EnsureStyles()
        {
            bool texDirty = fieldIdleTex == null || fieldFocusTex == null || texThemeRevision != NativeUiTheme.Revision;
            if (plain != null && button != null && button.normal.background != null
                && field != null && field.normal.background != null && inviteStyle != null
                && !texDirty && themeRevision == NativeUiTheme.Revision) return;
            if (texDirty)
            {
                texThemeRevision = NativeUiTheme.Revision;
                if (fieldIdleTex != null) { Destroy(fieldIdleTex); fieldIdleTex = null; }
                if (fieldFocusTex != null) { Destroy(fieldFocusTex); fieldFocusTex = null; }
                fieldIdleTex = MakeFrame(NativeUiTheme.InputBg, NativeUiTheme.Border);
                fieldFocusTex = MakeFrame(NativeUiTheme.InputBg, NativeUiTheme.Accent);
            }
            themeRevision = NativeUiTheme.Revision;
            chatSendStyle = null;
            plain = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true }, NativeFonts.Face.ChakraRegular);
            var ink = NativeUiTheme.Ink;
            plain.normal.textColor = ink;
            heading = NativeFonts.Apply(new GUIStyle(plain) { fontSize = 15 }, NativeFonts.Face.OxaniumSemiBold);
            heading.normal.textColor = NativeUiTheme.AccentSoft;
            button = new GUIStyle(NativeMenuSkin.Button(false)) { richText = false, wordWrap = true };
            field = NativeFonts.Apply(new GUIStyle(GUI.skin.textField)
            {
                richText = false,
                fontSize = 14,
                border = new RectOffset(3, 3, 3, 3),
                padding = new RectOffset(10, 10, 7, 7),
                margin = new RectOffset(3, 3, 3, 3),
            }, NativeFonts.Face.ChakraRegular);
            field.normal.background = field.hover.background = field.active.background = fieldIdleTex;
            field.focused.background = field.onFocused.background = fieldFocusTex;
            field.normal.textColor = field.hover.textColor = field.active.textColor =
                field.focused.textColor = field.onFocused.textColor = ink;
            chatInputStyle = new GUIStyle(field)
            {
                margin = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(0, 0, 0, 0),
            };
            chatInputStyle.normal.background = chatInputStyle.hover.background =
                chatInputStyle.active.background = chatInputStyle.focused.background = null;
            chatInputStyle.normal.textColor = chatInputStyle.hover.textColor =
                chatInputStyle.active.textColor = chatInputStyle.focused.textColor = ink;
            chatHintStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                richText = false,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            chatHintStyle.normal.textColor = NativeUiTheme.InkDim;
            inviteStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                richText = false,
                wordWrap = true,
                fontSize = 14,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            inviteStyle.normal.textColor = NativeUiTheme.AccentSoft;
            partyHeadStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                richText = false,
                wordWrap = false,
                fontSize = 13,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            partyHeadStyle.normal.textColor = NativeUiTheme.AccentSoft;
            partyRowStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                richText = false,
                wordWrap = true,
                fontSize = 12,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.ChakraRegular);
            partyRowStyle.normal.textColor = ink;
        }
        void Reveal(int action, float viewport)
        {
            if (pendingReveal != action || Event.current.type != EventType.Repaint) return;
            Rect rect = GUILayoutUtility.GetLastRect();
            if (rect.height <= 0 || viewport <= 0) return;
            float maxScroll = outerContentHeight > 0f ? Mathf.Max(0f, outerContentHeight - viewport) : float.MaxValue;
            if (rect.yMin < outerScroll.y + 12f) outerScroll.y = Mathf.Clamp(rect.yMin - 12f, 0f, maxScroll);
            else if (rect.yMax > outerScroll.y + viewport - 12f)
                outerScroll.y = Mathf.Clamp(rect.yMax - viewport + 12f, 0f, maxScroll);
            pendingReveal = -1;
        }

        // Always-on flight overlay (browser #chat lines + input, invite banner, compact party strip).
        void DrawOverlay(Game game)
        {
            var social = game.Social;
            EnsureStyles();
            double now = Time.unscaledTimeAsDouble;
            int old = GUI.depth; GUI.depth = -110;
            var prior = GUI.color;
            void Fill(Rect r, Color c) { var was = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = was; }
            try
            {
                // Browser #chat: left 20, bottom 196 (cockpit: bottom 36, max width 270; controls legend: bottom 310), width min(400, 46% of screen), gap 3.
                float s = NativeHUD.HudScale;
                if (s <= 0f) return;
                bool cockpit = app != null && app.View != null && app.View.Cockpit;
                float x = 20 * s, gap = 3 * s;
                float w = Mathf.Min(400 * s, Screen.width * .46f);
                if (cockpit) w = Mathf.Min(w, 270 * s);
                bool controlsLegend = !cockpit && app != null && app.ControlLegendRows().Length > 0;
                float chatBottom = Screen.height - (cockpit ? 36 : controlsLegend ? 310 : 196) * s;
                float inputH = 31 * s;
                float y = chatEntry ? chatBottom - inputH : chatBottom; // lines stack above the input row
                var lines = social.Lines;
                int n = lines.Count;
                int fs = Mathf.RoundToInt(14 * s), padX = Mathf.RoundToInt(10 * s), padY = Mathf.RoundToInt(3 * s);
                float borderW = 2 * s;
                var ink = NativeUiTheme.Ink;
                var teal = NativeUiTheme.Secondary;
                var enemy = NativeUiTheme.Danger;
                var lineEdge = NativeUiTheme.Secondary;
                var focusBorder = NativeUiTheme.Accent;
                var panel = NativeUiTheme.InputBg;
                // Styles are created per call; fonts are resolved per line via the Font overload of NativeFonts.ForText,
                // which does not cache, so no per-frame GUIStyle is stored in the fallback cache.
                var bodyStyle = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true, fontSize = fs, padding = new RectOffset(), margin = new RectOffset() };
                var nameStyle = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true, fontSize = fs, padding = new RectOffset(), margin = new RectOffset() };
                bodyStyle.normal.textColor = Color.white; nameStyle.normal.textColor = Color.white;
                var heights = new float[n]; var nameWs = new float[n];
                float total = gap * Mathf.Max(0, n - 1);
                for (int i = 0; i < n; i++)
                {
                    var l = lines[i];
                    bool named = !l.System && l.From.Length > 0;
                    string nm = named ? l.From + ": " : "";
                    nameStyle.font = NativeFonts.ForText(NativeFonts.Get(NativeFonts.Face.ChakraSemiBold), nm);
                    bodyStyle.font = NativeFonts.ForText(NativeFonts.Get(NativeFonts.Face.ChakraRegular), l.Text);
                    bodyStyle.fontStyle = l.Bot ? FontStyle.Italic : FontStyle.Normal;
                    nameWs[i] = named ? nameStyle.CalcSize(new GUIContent(nm)).x : 0;
                    float textW = w - borderW - 2 * padX - nameWs[i];
                    float textH = bodyStyle.CalcHeight(new GUIContent(l.Text), textW);
                    float nameH = named ? nameStyle.CalcHeight(new GUIContent(nm), nameWs[i]) : 0;
                    heights[i] = Mathf.Max(textH, nameH) + 2 * padY;
                    total += heights[i];
                }
                float rowY = y - total;
                for (int i = 0; i < n; i++)
                {
                    var l = lines[i];
                    float alpha = !(open && chatDirect) && 15 - (l.Until - now) > 14 ? .45f : 1f;
                    bool named = !l.System && l.From.Length > 0;
                    string nm = named ? l.From + ": " : "";
                    Color edge = l.Bot ? enemy : lineEdge;
                    Fill(new Rect(x, rowY, w, heights[i]), new Color(panel.r, panel.g, panel.b, .6f * alpha));
                    Fill(new Rect(x, rowY, borderW, heights[i]), new Color(edge.r, edge.g, edge.b, alpha));
                    float tx = x + borderW + padX;
                    if (named)
                    {
                        nameStyle.font = NativeFonts.ForText(NativeFonts.Get(NativeFonts.Face.ChakraSemiBold), nm);
                        Color nameTint = l.Bot ? enemy : teal;
                        GUI.color = new Color(nameTint.r, nameTint.g, nameTint.b, alpha);
                        GUI.Label(new Rect(tx, rowY + padY, nameWs[i], heights[i] - 2 * padY), nm, nameStyle);
                    }
                    bodyStyle.font = NativeFonts.ForText(NativeFonts.Get(NativeFonts.Face.ChakraRegular), l.Text);
                    bodyStyle.fontStyle = l.Bot ? FontStyle.Italic : FontStyle.Normal;
                    GUI.color = new Color(ink.r, ink.g, ink.b, alpha);
                    GUI.Label(new Rect(tx + nameWs[i], rowY + padY, w - borderW - 2 * padX - nameWs[i], heights[i] - 2 * padY),
                        l.Text, bodyStyle);
                    rowY += heights[i] + gap;
                }
                GUI.color = prior;
                if (chatEntry)
                {
                    var inputRect = new Rect(x, y, w - 70 * s, inputH);
                    Fill(inputRect, focusBorder);
                    Fill(new Rect(inputRect.x + 1, inputRect.y + 1, inputRect.width - 2, inputRect.height - 2), NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .92f));
                    chatInputStyle.fontSize = fs;
                    chatInputStyle.padding.left = chatInputStyle.padding.right = padX;
                    chatInputStyle.padding.top = chatInputStyle.padding.bottom = Mathf.RoundToInt(6 * s);
                    chatInputStyle.font = NativeFonts.ForText(NativeFonts.Get(NativeFonts.Face.ChakraRegular), message);
                    GUI.SetNextControlName("sectorChatEntry");
                    message = GUI.TextField(inputRect, message, 140, chatInputStyle);
                    var baseSend = NativeMenuSkin.Button(false);
                    if (chatSendStyle == null || chatSendStyle.normal.background == null)
                    {
                        chatSendStyle = new GUIStyle(baseSend)
                        {
                            wordWrap = false,
                            alignment = TextAnchor.MiddleCenter,
                            padding = new RectOffset(0, 0, 0, 0),
                            margin = new RectOffset(0, 0, 0, 0),
                        };
                    }
                    chatSendStyle.fontSize = fs;
                    if (GUI.Button(new Rect(x + w - 66 * s, y, 66 * s, inputH), "SEND", chatSendStyle))
                    { if (message.Trim().Length > 0) game.SendSocial("chat", message); Close(); }
                    GUI.FocusControl("sectorChatEntry");
                    const string hint = "ENTER send · ESC cancel";
                    chatHintStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(12 * s));
                    var hintStyle = NativeFonts.ForText(chatHintStyle, hint);
                    if (!ReferenceEquals(hintStyle, chatHintStyle)) hintStyle.fontSize = chatHintStyle.fontSize;
                    float hintH = Mathf.Max(24 * s, Mathf.Ceil(hintStyle.lineHeight + 4 * s));
                    GUI.Label(new Rect(x, y + inputH + 4 * s, w, hintH), hint, hintStyle);
                }
                duelToast.Draw(game, heading, plain, button, app.IsOverlayOpen);
                if (HasPendingInvite(social))
                {
                    GUI.color = Color.white;
                    int secs = Mathf.CeilToInt((float)social.InvitationSecondsLeft(now));
                    string key = lastInput != null ? lastInput.Options.BindingHint("accept", false) : "U";
                    string banner = "PARTY INVITE from " + social.InvitationFrom + " · " + secs + " s · press " + key + " to join";
                    inviteStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(14f * s));
                    GUIStyle style = TextStyle(inviteStyle, banner);
                    measureContent.text = banner;
                    style.CalcMinMaxWidth(measureContent, out _, out float maxTextW);
                    float invitePadX = 14f * s, invitePadY = 6f * s;
                    float maxCardW = Mathf.Max(160f * s, Screen.width - 32f * s);
                    float cardW = Mathf.Min(maxCardW, Mathf.Ceil(maxTextW) + invitePadX * 2f);
                    float textH = Mathf.Ceil(style.CalcHeight(measureContent, cardW - invitePadX * 2f));
                    float cardH = textH + invitePadY * 2f;
                    float iy = NativeDuelToast.Visible(game) ? 208f * s : 132f * s;
                    var card = new Rect((Screen.width - cardW) * .5f, iy, cardW, cardH);
                    DrawOverlayCard(card, s);
                    GUI.Label(new Rect(card.x + invitePadX, card.y + invitePadY, cardW - invitePadX * 2f, textH), measureContent, style);
                }
                if (social.Code != null && social.Members.Count > 1)
                {
                    GUI.color = Color.white;
                    float partyPadX = 10f * s, partyPadY = 8f * s, rowGap = 2f * s;
                    partyHeadStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s));
                    partyRowStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * s));
                    string headText = "PARTY " + social.Code;
                    GUIStyle headStyle = TextStyle(partyHeadStyle, headText);
                    measureContent.text = headText;
                    Vector2 headSize = headStyle.CalcSize(measureContent);
                    float maxInnerW = Mathf.Max(130f * s, Mathf.Min(240f * s, Screen.width * .36f - partyPadX * 2f));
                    float innerW = Mathf.Min(maxInnerW, Mathf.Max(130f * s, Mathf.Ceil(headSize.x)));
                    partyRows.Clear();
                    foreach (var m in social.Members)
                    {
                        string row = (m.Leader ? "* " : "") + m.Name + (m.Busy.Length > 0 ? " · " + m.Busy : "");
                        GUIStyle rowStyle = TextStyle(partyRowStyle, row);
                        measureContent.text = row;
                        rowStyle.CalcMinMaxWidth(measureContent, out _, out float rowMaxW);
                        innerW = Mathf.Min(maxInnerW, Mathf.Max(innerW, Mathf.Ceil(rowMaxW)));
                        partyRows.Add((row, rowStyle, 0f));
                    }
                    float headH = Mathf.Ceil(headSize.y), rowsH = 0f;
                    for (int i = 0; i < partyRows.Count; i++)
                    {
                        measureContent.text = partyRows[i].text;
                        float rh = Mathf.Ceil(partyRows[i].style.CalcHeight(measureContent, innerW));
                        partyRows[i] = (partyRows[i].text, partyRows[i].style, rh);
                        rowsH += rh + (i > 0 ? rowGap : 0f);
                    }
                    float cardW = innerW + partyPadX * 2f;
                    float cardH = partyPadY * 2f + headH + (partyRows.Count > 0 ? 4f * s + rowsH : 0f);
                    float px, py;
                    if (!FirstOutingVisible(game, cockpit))
                    {
                        px = 16f * s;
                        py = 60f * s;
                    }
                    else
                    {
                        px = Screen.width - 16f * s - cardW;
                        int feedCount = game.Death?.Feed?.Count ?? 0;
                        py = 14f * s + (feedCount > 0 ? feedCount * 28f * s + 6f * s : 0f);
                        var hud = GetComponent<NativeHUD>();
                        if (hud != null && hud.TryTargetCardBounds(out var targetBounds) && targetBounds.Valid)
                        {
                            var candidate = new Rect(px, py, cardW, cardH);
                            var targetRect = new Rect((float)targetBounds.X, (float)targetBounds.Y,
                                (float)targetBounds.Width, (float)targetBounds.Height);
                            if (candidate.Overlaps(targetRect))
                                py = targetRect.yMax + 8f * s;
                        }
                    }
                    var partyBox = new Rect(px, py, cardW, cardH);
                    DrawOverlayCard(partyBox, s);
                    float ry = partyBox.y + partyPadY;
                    GUI.Label(new Rect(partyBox.x + partyPadX, ry, innerW, headH), headText, headStyle);
                    ry += headH + 4f * s;
                    for (int i = 0; i < partyRows.Count; i++)
                    {
                        GUI.Label(new Rect(partyBox.x + partyPadX, ry, innerW, partyRows[i].height), partyRows[i].text, partyRows[i].style);
                        ry += partyRows[i].height + rowGap;
                    }
                }
            }
            finally { GUI.color = prior; GUI.depth = old; }
        }

        void OnGUI()
        {
            var game = app?.CurrentGame;
            bool overlayAllowed = (!app.IsOverlayOpen && !lastBlocked) || (open && chatDirect && !lastBlocked);
            if (game != null && game.Social.Supported && game.Session.Connected && game.Playing
                && overlayAllowed) DrawOverlay(game);
            if (open && chatDirect) return; // compact entry replaces the full panel
            if (!open || game == null || !game.Social.Supported || !game.Session.Connected) return;
            var social = game.Social;
            EnsureStyles();
            int old = GUI.depth; GUI.depth = -120;
            // Centred live-style menu panel (#menu skin). Only this panel swaps the skin; restored in finally.
            var priorSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                if (clearChatFocus)
                {
                    clearChatFocus = false;
                    if (GUI.GetNameOfFocusedControl() == "sectorChatEntry") GUIUtility.keyboardControl = 0;
                }
                float w = Mathf.Min(485, Screen.width - 24), h = Mathf.Min(530, Screen.height - 24);
                var rect = new Rect(12, 12, w, h);
                GUILayout.BeginArea(rect, NativeMenuSkin.Dialog);
                bool closeClicked = false;
                GUILayout.BeginHorizontal();
                const string panelTitle = "SECTOR CHAT & PARTY  ·  ESC / B close";
                GUILayout.Label(panelTitle, TextStyle(NativeMenuSkin.Heading, panelTitle));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("CLOSE", NativeMenuSkin.Button(false), GUILayout.Width(72))) closeClicked = true;
                GUILayout.EndHorizontal();
                float viewport = outerViewport > 0f ? outerViewport : Mathf.Max(96f, h - 72f);
                outerScroll = GUILayout.BeginScrollView(outerScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.ExpandHeight(true));
                outerScroll.x = 0f;
                GUILayout.BeginVertical(GUILayout.Width(Mathf.Max(120f, w - 42f)));
                var actions = Actions(game);
                selected = Mathf.Clamp(selected, 0, actions.Count - 1);
                const string padHint = "PAD: UP/DOWN select · A act · B close · LEFT/RIGHT choose code letter · X add · Y erase";
                GUILayout.Label(padHint, TextStyle(NativeMenuSkin.Note, padHint));
                string selection = "Selected: " + actions[selected] + " · code letter " + Alphabet[codeLetter];
                GUILayout.Label(selection, NativeFonts.ForText(NativeMenuSkin.Note, selection));
                scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(Mathf.Min(164, h * .31f)));
                scroll.x = 0f;
                // No rich text / HTML interpolation: names and messages remain plain text.
                foreach (var line in social.Lines)
                {
                    string content = (line.From.Length > 0 ? line.From + ": " : "") + line.Text;
                    GUILayout.Label(content, NativeFonts.ForText(GUI.skin.label, content));
                }
                GUILayout.EndScrollView();
                if (social.ChatDisabled) GUILayout.Label("Chat unavailable for this account.", NativeMenuSkin.Note);
                else if (game.Playing)
                {
                    GUILayout.BeginHorizontal();
                    GUI.SetNextControlName("sectorChatEntry");
                    message = GUILayout.TextField(message, 140, NativeFonts.ForText(field, message));
                    Reveal(0, viewport);
                    if (GUILayout.Button("SEND", NativeMenuSkin.Button(selected == 0), GUILayout.Width(65))) { game.SendSocial("chat", message); message = ""; chatEntry = false; chatEntryFocused = false; GUIUtility.keyboardControl = 0; }
                    GUILayout.EndHorizontal();
                    if (chatEntry) GUI.FocusControl("sectorChatEntry");
                }
                DrawCallsign(game);
                GUILayout.Label(social.Code == null ? "Fly with friends: same team in ranked and practice" : "Party code. Share it with a friend:", NativeMenuSkin.Note);
                if (social.Code == null)
                {
                    if (GUILayout.Button("CREATE PARTY", NativeMenuSkin.Button(selected == 1))) game.SendSocial("pcreate");
                    Reveal(1, viewport);
                }
                else
                {
                    string partyCode = "Code: " + social.Code + (social.Leader ? "  ·  leader" : "");
                    GUILayout.Label(partyCode, NativeFonts.ForText(GUI.skin.label, partyCode));
                    foreach (var member in social.Members)
                    {
                        string summary = (member.Leader ? "★ " : "") + member.Name + " · " + NativeSocial.HullLabel(member.Hull)
                            + " · " + member.Rating + (member.Busy.Length > 0 ? " · " + member.Busy : "");
                        GUILayout.Label(summary, NativeFonts.ForText(GUI.skin.label, summary));
                    }
                    if (GUILayout.Button("LEAVE PARTY", NativeMenuSkin.Button(selected == 1))) game.SendSocial("pleave");
                    Reveal(1, viewport);
                }
                if (social.Code == null)
                {
                    bool joinSubmit = SubmitKey("socialJoinCode");
                    GUILayout.BeginHorizontal();
                    GUI.SetNextControlName("socialJoinCode");
                    joinCode = System.Text.RegularExpressions.Regex.Replace(
                        GUILayout.TextField(joinCode, 5, NativeFonts.ForText(field, joinCode)).ToUpperInvariant(),
                        "[^A-Z0-9]", "");
                    if (GUILayout.Button("JOIN CODE", NativeMenuSkin.Button(selected == 2), GUILayout.Width(110)) || joinSubmit) JoinByCode(game);
                    Reveal(2, viewport);
                    GUILayout.EndHorizontal();
                }
                if (HasPendingInvite(social))
                {
                    string invitation = "Invite from " + social.InvitationFrom + " · expires in 20 s";
                    GUILayout.Label(invitation, NativeFonts.ForText(NativeMenuSkin.Note, invitation));
                    int acceptIndex = social.Code == null ? 3 : 2;
                    if (GUILayout.Button("ACCEPT INVITE", NativeMenuSkin.Button(selected == acceptIndex))) AcceptInvitation(game, Time.unscaledTimeAsDouble);
                    Reveal(acceptIndex, viewport);
                }
                if (game.Playing && game.Sector == "hub")
                {
                    GUILayout.Label("Hub pilots (choose a pilot to invite):", NativeMenuSkin.Note);
                    int action = social.Code == null ? 3 : 2;
                    if (HasPendingInvite(social)) action++;
                    foreach (var pilot in social.HubPilots)
                    {
                        if (!pilot.Available) continue;
                        string label = "INVITE " + pilot.Name;
                        if (GUILayout.Button(label, NativeFonts.ForText(NativeMenuSkin.Button(selected == action), label))) game.SendSocial("pinvite", pilotId: pilot.Id);
                        Reveal(action++, viewport);
                    }
                }
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint)
                    outerContentHeight = GUILayoutUtility.GetLastRect().height;
                GUILayout.EndScrollView();
                if (Event.current.type == EventType.Repaint)
                {
                    outerViewport = GUILayoutUtility.GetLastRect().height;
                    pendingReveal = -1;
                }
                GUILayout.EndArea();
                NativeMenuSkin.Fill(new Rect(rect.x, rect.y, rect.width, 3), NativeUiTheme.Accent);
                if (Event.current.type == EventType.MouseDown) { GUIUtility.keyboardControl = 0; chatEntry = false; }
                string focusedControl = GUI.GetNameOfFocusedControl();
                callsignFocused = GUIUtility.keyboardControl != 0 && focusedControl == "socialCallsign";
                joinCodeFocused = GUIUtility.keyboardControl != 0 && focusedControl == "socialJoinCode";
                chatEntryFocused = GUIUtility.keyboardControl != 0 && focusedControl == "sectorChatEntry";
                if (closeClicked) Close();
            }
            finally { GUI.skin = priorSkin; GUI.depth = old; }
        }
    }
}
