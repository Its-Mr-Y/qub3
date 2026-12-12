using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // IMGUI text fields are native Unity controls; no browser view, network transport or synthetic presence.
    public sealed class NativeSocialPanel : MonoBehaviour
    {
        NativeApp app;
        bool open, chatEntry;
        string message = "", joinCode = "";
        Vector2 scroll, outerScroll;
        GUIStyle plain, heading, button, field;
        int pendingReveal = -1;
        int capturedGeneration = -1, selected, codeLetter;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public bool OwnsInput => open;
        public void Attach(NativeApp host) { app = host; }
        void Close() { open = chatEntry = false; message = joinCode = ""; selected = pendingReveal = 0; outerScroll = scroll = Vector2.zero; }
        public void Retire() { Close(); capturedGeneration = -1; }

        // Called after Game.Pump, before flight/menu key dispatch. The opening/closing frame is neutral.
        public bool Capture(Game game, bool blocked, Keyboard keyboard, Gamepad pad, double now)
        {
            if (game == null || game.Fatal || !game.Welcomed || !game.Session.Connected
                || !game.Social.Supported || game.Generation != game.Session.Generation || blocked)
            {
                bool wasOpen = open;
                Close(); capturedGeneration = -1;
                return wasOpen;
            }
            if (capturedGeneration != game.Generation) { Close(); capturedGeneration = game.Generation; }
            game.Social.Expire(now);
            bool toggle = (keyboard?.tabKey.wasPressedThisFrame ?? false)
                || (app.MenuOpenForSocial && (pad?.leftShoulder.wasPressedThisFrame ?? false));
            bool enter = keyboard?.enterKey.wasPressedThisFrame ?? false;
            bool escape = keyboard?.escapeKey.wasPressedThisFrame ?? false;
            bool accept = pad?.buttonSouth.wasPressedThisFrame ?? false;
            if (!open && toggle) { open = true; return true; }
            // Original U accepts only an unexpired server invitation; the server still owns membership.
            if (!open && (keyboard?.uKey.wasPressedThisFrame ?? false) && !app.MenuOpenForSocial
                && app.FlightControlsReady && game.LocalAlive && game.Social.InvitationCode != null)
            {
                game.SendSocial("pjoin", game.Social.InvitationCode);
                return true; // do not reinterpret this input as flight intent
            }
            // Original Enter opens chat directly from admitted flight, not Tab then Enter.
            if (!open && enter && !app.MenuOpenForSocial && app.FlightControlsReady && game.LocalAlive
                && game.Playing && !game.Social.ChatDisabled)
            {
                open = chatEntry = true;
                pendingReveal = 0;
                return true; // neutralize the opening edge before menu, gun and flight input
            }
            if (!open) return false;
            if (escape || (toggle && !chatEntry) || (pad?.buttonEast.wasPressedThisFrame ?? false)) { Close(); return true; }
            if (chatEntry && (enter || accept))
            {
                game.SendSocial("chat", message);
                message = ""; chatEntry = false;
            }
            else if (!chatEntry)
            {
                // Dynamic list contains ONLY accepted server presence and current-generation facts.
                var actions = Actions(game);
                if (selected >= actions.Count) selected = actions.Count - 1;
                if (pad?.dpad.up.wasPressedThisFrame ?? false)
                { selected = (selected + actions.Count - 1) % actions.Count; pendingReveal = selected; }
                if (pad?.dpad.down.wasPressedThisFrame ?? false)
                { selected = (selected + 1) % actions.Count; pendingReveal = selected; }
                if (pad?.dpad.left.wasPressedThisFrame ?? false) codeLetter = (codeLetter + Alphabet.Length - 1) % Alphabet.Length;
                if (pad?.dpad.right.wasPressedThisFrame ?? false) codeLetter = (codeLetter + 1) % Alphabet.Length;
                if ((pad?.buttonWest.wasPressedThisFrame ?? false) && joinCode.Length < 5) joinCode += Alphabet[codeLetter];
                if ((pad?.buttonNorth.wasPressedThisFrame ?? false) && joinCode.Length > 0) joinCode = joinCode.Substring(0, joinCode.Length - 1);
                if (accept) Act(game, actions[selected]);
                else if (enter && game.Playing && !game.Social.ChatDisabled) chatEntry = true;
            }
            return true;
        }

        // Index 0 is always a safe no-op when chat is unavailable; no invented invite targets.
        List<string> Actions(Game game)
        {
            var actions = new List<string> { game.Playing && !game.Social.ChatDisabled ? "CHAT" : "SOCIAL" };
            actions.Add(game.Social.Code == null ? "CREATE" : "LEAVE");
            if (game.Social.Code == null) actions.Add("JOIN CODE");
            if (game.Social.InvitationCode != null) actions.Add("ACCEPT INVITE");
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
            else if (action == "JOIN CODE") game.SendSocial("pjoin", joinCode.Trim());
            else if (action == "ACCEPT INVITE") game.SendSocial("pjoin", game.Social.InvitationCode);
            else if (action.StartsWith("INVITE ", StringComparison.Ordinal))
            {
                int split = action.LastIndexOf('#');
                if (split >= 0 && int.TryParse(action.Substring(split + 1), out int id))
                    game.SendSocial("pinvite", pilotId: id);
            }
        }

        void EnsureStyles()
        {
            if (plain != null) return;
            plain = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { richText = false, wordWrap = true }, NativeFonts.Face.ChakraRegular);
            heading = NativeFonts.Apply(new GUIStyle(plain) { fontSize = 15 }, NativeFonts.Face.OxaniumSemiBold);
            button = NativeFonts.Apply(new GUIStyle(GUI.skin.button) { richText = false, wordWrap = true }, NativeFonts.Face.ChakraSemiBold);
            field = NativeFonts.Apply(new GUIStyle(GUI.skin.textField) { richText = false }, NativeFonts.Face.ChakraRegular);
        }
        void Reveal(int action, float viewport)
        {
            if (pendingReveal != action || Event.current.type != EventType.Repaint) return;
            Rect rect = GUILayoutUtility.GetLastRect();
            if (rect.height <= 0) return;
            if (rect.yMin < outerScroll.y + 12f) outerScroll.y = Mathf.Max(0, rect.yMin - 12f);
            else if (rect.yMax > outerScroll.y + viewport - 12f)
                outerScroll.y = Mathf.Max(0, rect.yMax - viewport + 12f);
            pendingReveal = -1;
        }

        void OnGUI()
        {
            var game = app?.CurrentGame;
            if (!open || game == null || !game.Social.Supported || !game.Session.Connected) return;
            var social = game.Social;
            EnsureStyles();
            int old = GUI.depth; GUI.depth = -120;
            try
            {
                float w = Mathf.Min(485, Screen.width - 24), h = Mathf.Min(530, Screen.height - 24);
                GUILayout.BeginArea(new Rect(12, 12, w, h), GUI.skin.box);
                GUILayout.Label("SECTOR CHAT & PARTY  ·  TAB / ESC close", heading);
                float viewport = Mathf.Max(96f, h - 48f);
                outerScroll = GUILayout.BeginScrollView(outerScroll, GUILayout.Height(viewport));
                GUILayout.Label("Server-authored messages · same-sector chat · maximum 8 / 15 s", plain);
                var actions = Actions(game);
                selected = Mathf.Clamp(selected, 0, actions.Count - 1);
                GUILayout.Label("PAD: UP/DOWN select · A act · B close · LEFT/RIGHT choose code letter · X add · Y erase", plain);
                string selection = "Selected: " + actions[selected] + " · code letter " + Alphabet[codeLetter];
                GUILayout.Label(selection, NativeFonts.ForText(plain, selection));
                scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(Mathf.Min(164, h * .31f)));
                // No rich text / HTML interpolation: names and messages remain plain text.
                foreach (var line in social.Lines)
                {
                    string content = (line.From.Length > 0 ? line.From + ": " : "") + line.Text;
                    GUILayout.Label(content, NativeFonts.ForText(plain, content));
                }
                GUILayout.EndScrollView();
                if (social.ChatDisabled) GUILayout.Label("Chat unavailable for this account (server moderation).", plain);
                else if (game.Playing)
                {
                    GUILayout.BeginHorizontal();
                    GUI.SetNextControlName("sectorChatEntry");
                    message = GUILayout.TextField(message, 140, NativeFonts.ForText(field, message));
                    Reveal(0, viewport);
                    if (GUILayout.Button("SEND", button, GUILayout.Width(65))) { game.SendSocial("chat", message); message = ""; chatEntry = false; }
                    GUILayout.EndHorizontal();
                    if (chatEntry) GUI.FocusControl("sectorChatEntry");
                }
                GUILayout.Label("PARTY · leader and member status are server-authored; matchmaking is not available here.", plain);
                if (social.Code == null)
                {
                    if (GUILayout.Button("CREATE PARTY", button)) game.SendSocial("pcreate");
                    Reveal(1, viewport);
                }
                else
                {
                    string partyCode = "Code: " + social.Code + (social.Leader ? "  ·  leader" : "");
                    GUILayout.Label(partyCode, NativeFonts.ForText(plain, partyCode));
                    foreach (var member in social.Members)
                    {
                        string summary = (member.Leader ? "★ " : "") + member.Name + " · " + member.Hull
                            + " · " + member.Rating + (member.Busy.Length > 0 ? " · " + member.Busy : "");
                        GUILayout.Label(summary, NativeFonts.ForText(plain, summary));
                    }
                    if (GUILayout.Button("LEAVE PARTY", button)) game.SendSocial("pleave");
                    Reveal(1, viewport);
                }
                if (social.Code == null)
                {
                    GUILayout.BeginHorizontal();
                    joinCode = GUILayout.TextField(joinCode, 5, field);
                    if (GUILayout.Button("JOIN CODE", button, GUILayout.Width(110))) game.SendSocial("pjoin", joinCode.Trim());
                    Reveal(2, viewport);
                    GUILayout.EndHorizontal();
                }
                if (social.InvitationCode != null)
                {
                    string invitation = "Invite from " + social.InvitationFrom + " · expires in 20 s";
                    GUILayout.Label(invitation, NativeFonts.ForText(plain, invitation));
                    if (GUILayout.Button("ACCEPT INVITE", button)) game.SendSocial("pjoin", social.InvitationCode);
                    Reveal(social.Code == null ? 3 : 2, viewport);
                }
                if (game.Playing && game.Sector == "hub")
                {
                    GUILayout.Label("Hub pilots (server presence; choose a pilot to invite):", plain);
                    int action = social.Code == null ? 3 : 2;
                    if (social.InvitationCode != null) action++;
                    foreach (var pilot in social.HubPilots)
                    {
                        if (!pilot.Available) continue;
                        string label = "INVITE " + pilot.Name;
                        if (GUILayout.Button(label, NativeFonts.ForText(button, label))) game.SendSocial("pinvite", pilotId: pilot.Id);
                        Reveal(action++, viewport);
                    }
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.depth = old; }
        }
    }
}
