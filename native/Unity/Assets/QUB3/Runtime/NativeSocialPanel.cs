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
        bool open, chatEntry, boardHeld;
        string message = "", joinCode = "";
        Vector2 scroll, outerScroll, boardScroll;
        GUIStyle plain, heading, button, field;
        int pendingReveal = -1;
        int capturedGeneration = -1, selected, codeLetter;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        public bool OwnsInput => open;
        public bool BoardHeld => boardHeld;
        public void Attach(NativeApp host) { app = host; }
        void Close() { open = chatEntry = boardHeld = false; message = joinCode = ""; selected = pendingReveal = 0; outerScroll = scroll = boardScroll = Vector2.zero; }
        public void Retire() { Close(); capturedGeneration = -1; }

        // Called after Game.Pump, before flight/menu key dispatch. The opening/closing frame is neutral.
        public bool Capture(Game game, bool blocked, Keyboard keyboard, Gamepad pad, double now,
            NativeFlightInput input)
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
            // Tab / View is the original held scoreboard action. The native-only
            // social panel remains a SEPARATE optional menu+LB shortcut.
            boardHeld = !open && !app.MenuOpenForSocial && game.Playing && app.FlightControlsReady
                && (input.Held("board", keyboard, Mouse.current) || input.PadHeld("board", pad));
            bool toggle = app.MenuOpenForSocial && (pad?.leftShoulder.wasPressedThisFrame ?? false);
            bool enter = keyboard?.enterKey.wasPressedThisFrame ?? false;
            bool escape = keyboard?.escapeKey.wasPressedThisFrame ?? false;
            bool accept = pad?.buttonSouth.wasPressedThisFrame ?? false;
            if (!open && toggle) { open = true; return true; }
            // Original U accepts only an unexpired server invitation; the server still owns membership.
            if (!open && (input.Pressed("accept", keyboard, Mouse.current)
                || input.PadPressed("accept", pad)) && !app.MenuOpenForSocial
                && app.FlightControlsReady && game.LocalAlive && game.Social.InvitationCode != null)
            {
                game.SendSocial("pjoin", game.Social.InvitationCode);
                return true; // do not reinterpret this input as flight intent
            }
            // Original Enter opens chat directly from admitted flight, not Tab then Enter.
            if (!open && (input.Pressed("chat", keyboard, Mouse.current)
                || input.PadPressed("chat", pad))
                && !app.MenuOpenForSocial && app.FlightControlsReady && game.LocalAlive
                && game.Playing && !game.Social.ChatDisabled)
            {
                open = chatEntry = true;
                pendingReveal = 0;
                return true; // neutralize the opening edge before menu, gun and flight input
            }
            if (!open && (input.Pressed("invite", keyboard, Mouse.current)
                || input.PadPressed("invite", pad)) && !app.MenuOpenForSocial
                && app.FlightControlsReady && game.LocalAlive && game.Playing && game.Sector == "hub")
            {
                int aimed = AimedAvailablePilot(game, now);
                if (aimed > 0) game.SendSocial("pinvite", pilotId: aimed);
                return true; // do not let the mapped invite key also fly/fire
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

        // Held, read-only board: current accepted scores and scoped human roster;
        // live K/A/D rows are unavailable until the authoritative result arrives.
        void DrawBoard(Game game)
        {
            EnsureStyles();
            float w = Mathf.Min(485, Screen.width - 24), h = Mathf.Min(360, Screen.height - 24);
            int old = GUI.depth; GUI.depth = -119;
            try {
                GUILayout.BeginArea(new Rect(Screen.width - w - 12, 12, w, h), GUI.skin.box);
                GUILayout.Label("SCOREBOARD · HOLD BOUND BOARD KEY", heading);
                var match = game.Matches;
                if (match.Current(game.Generation, game.WorldEpoch, game.MatchMid))
                    GUILayout.Label(match.Mode.ToUpperInvariant() + " · " + match.Score0 + "–" + match.Score1
                        + " · " + match.Seconds + "s (server)", plain);
                else if (match.Finished != null)
                    GUILayout.Label(match.Finished.Mode.ToUpperInvariant() + " · " + match.Finished.Score0
                        + "–" + match.Finished.Score1 + " (accepted result)", plain);
                else GUILayout.Label("Sector pilot roster · no current arena scores", plain);
                boardScroll = GUILayout.BeginScrollView(boardScroll);
                if (match.Finished != null)
                    foreach (var row in match.Finished.Rows)
                        GUILayout.Label(row.Name + "  K " + row.Kills + "  A " + row.Assists
                            + "  D " + row.Deaths + " (result)", plain);
                else {
                    foreach (var ship in game.Ships.Values.OrderBy(s => s.AdmissionOrder))
                        if (ship.Id > 0 && ship.Human == true && !ship.Hidden
                            && ship.ScopeGeneration == game.Generation && ship.ScopeWorldEpoch == game.WorldEpoch
                            && ship.ScopeMid == game.MatchMid && ship.Samples.Count > 0)
                            GUILayout.Label(ship.Name + " · team " + ship.Team + " · K/A/D unavailable", plain);
                }
                GUILayout.EndScrollView();
                GUILayout.EndArea();
            }
            finally { GUI.depth = old; }
        }

        void OnGUI()
        {
            var game = app?.CurrentGame;
            if (!open && boardHeld && game != null && game.Session.Connected) DrawBoard(game);
            if (!open || game == null || !game.Social.Supported || !game.Session.Connected) return;
            var social = game.Social;
            EnsureStyles();
            int old = GUI.depth; GUI.depth = -120;
            try
            {
                float w = Mathf.Min(485, Screen.width - 24), h = Mathf.Min(530, Screen.height - 24);
                GUILayout.BeginArea(new Rect(12, 12, w, h), GUI.skin.box);
                GUILayout.Label("SECTOR CHAT & PARTY  ·  ESC / B close", heading);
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
