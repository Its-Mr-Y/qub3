using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Live #menu flight deck (public/_head.html): keyboard/pad row registry, header, station nav,
    // "Fly together" accordions, latest update and footer. Every action calls the same public
    // Game/social entry points as before; nothing here grants state locally.
    public sealed partial class NativeApp
    {
        struct MenuRow { public string Id; public Action Activate; }

        // Rows register while drawing, in live order; disabled rows are never listed.
        List<MenuRow> menuRows = new List<MenuRow>(), menuRowsDrawing = new List<MenuRow>();
        string selectedRowId;
        // Mouse clicks run after drawing ends: Sign out drops `game` synchronously.
        Action menuClicked;
        bool menuMeasureRows, menuTextFocused, menuClearFocus;
        NativePanelLayout.Bounds menuPanelBounds;
        public string SelectedMenuRow => selected >= 0 && selected < menuRows.Count ? menuRows[selected].Id : null;

        void BeginMenuRows() { menuRowsDrawing.Clear(); menuMeasureRows = false; }

        void PublishMenuRows()
        {
            if (Event.current.type != EventType.Repaint) return;
            var published = menuRows;
            menuRows = menuRowsDrawing;
            menuRowsDrawing = published;
            // Selection follows its row when rows appear or disappear above it.
            int at = selectedRowId == null ? -1 : menuRows.FindIndex(r => r.Id == selectedRowId);
            if (at >= 0) selected = at;
            else if (selected >= menuRows.Count) selected = Math.Max(0, menuRows.Count - 1);
        }

        void ForgetMenuRows()
        {
            menuRows.Clear();
            menuTextFocused = false;
        }

        // Returns the drawn rect so callers can overlay right-aligned summary text.
        Rect MenuRowButton(string id, string caption, Func<bool, GUIStyle> style, bool enabled, Action activate,
            params GUILayoutOption[] options)
        {
            bool prior = GUI.enabled;
            bool on = prior && enabled;
            var drawn = style(on && menuRowsDrawing.Count == selected);
            GUI.enabled = on;
            bool clicked = GUILayout.Button(caption, NativeFonts.ForText(drawn, caption), options);
            GUI.enabled = prior;
            var rect = GUILayoutUtility.GetLastRect();
            if (!on) return rect;
            int index = menuRowsDrawing.Count;
            if (menuMeasureRows) MeasureMenuSelection(index);
            menuRowsDrawing.Add(new MenuRow { Id = id, Activate = activate });
            if (clicked)
            {
                selected = index;
                selectedRowId = id;
                menuClicked = activate;
            }
            return rect;
        }

        void MenuNote(string text) => GUILayout.Label(text, NativeFonts.ForText(NativeMenuSkin.Note, text));
        void MenuEyebrow(string text) => GUILayout.Label(text, NativeMenuSkin.Eyebrow);

        // ---------------------------------------------------------------- header

        string pilotEdit, pilotSynced, pilotSent, pilotError;
        double pilotSavedAt = -100;
        bool pilotWasFocused, devNotesOpen, projectsMenuOpen;
        string hiddenGoalPilot, hiddenGoalText;

        bool CanRename => game != null && game.NameSupported && !game.NameRequired && !game.NamePending
            && game.Welcomed && !game.Fatal && !hostFailed && session != null && session.Connected;

        // Returns true on the frame Enter was pressed inside the named field.
        static bool SubmitKey(string control)
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter)
                || GUI.GetNameOfFocusedControl() != control) return false;
            e.Use();
            GUIUtility.keyboardControl = 0;
            return true;
        }

        void DrawPilotField()
        {
            string current = game.Callsign ?? "";
            if (pilotEdit == null || current != pilotSynced)
            {
                if (pilotSent != null && current == pilotSent)
                {
                    pilotSavedAt = Time.realtimeSinceStartupAsDouble;
                    pilotError = null;
                }
                pilotSent = null;
                pilotEdit = pilotSynced = current;
            }
            bool saved = Time.realtimeSinceStartupAsDouble - pilotSavedAt < 2.5;
            MenuEyebrow(saved ? "PILOT  ✓ Saved" : "PILOT");
            bool submit = SubmitKey("menuPilot");
            if (submit) pilotWasFocused = false;
            bool prior = GUI.enabled;
            GUI.enabled = prior && CanRename;
            GUI.SetNextControlName("menuPilot");
            pilotEdit = GUILayout.TextField(pilotEdit, 16, NativeFonts.ForText(GUI.skin.textField, pilotEdit));
            GUI.enabled = prior;
            if (!string.IsNullOrEmpty(pilotError))
                MenuNote(pilotError);
            bool focusedNow = GUI.GetNameOfFocusedControl() == "menuPilot";
            bool blurred = pilotWasFocused && !focusedNow && Event.current.type == EventType.Repaint;
            if (Event.current.type == EventType.Repaint) pilotWasFocused = focusedNow;
            if ((!submit && !blurred) || !CanRename) return;
            string clean = DuelPresentation.SanitizeCallsign(pilotEdit);
            if (clean != null && clean != current)
            {
                // Native protocol admits only `pname`; the accepted reply updates Callsign.
                pilotError = null;
                game.Session.Send(new JObject { ["t"] = "pname", ["callsign"] = clean });
                pilotSent = clean;
            }
            else
            {
                pilotError = null;
                pilotEdit = current;
            }
        }

        // Live netStatus(): link state, pilot count and account, with an ally/enemy dot.
        string ConnectionStatusLine(out Color? dot)
        {
            bool online = session != null && session.Connected && game.Welcomed;
            dot = online ? NativeUiTheme.Secondary : NativeUiTheme.Danger;
            // #net starts as "Connecting…"; "unreachable" follows a failed attempt or a lost link.
            bool connecting = session != null && (session.Connected
                ? !game.Welcomed : session.Generation == 0 && session.ReconnectAttempt == 0);
            if (!online) return connecting ? "Connecting…" : "Server unreachable, retrying…";
            string line = "Online";
            if (game.OnlinePilots is int pilots)
                line += " · " + pilots + " pilot" + (pilots == 1 ? "" : "s") + " connected";
            if (!string.IsNullOrEmpty(game.SignedInUser))
                line += " · signed in as " + game.SignedInUser;
            return line;
        }

        void DrawMenuHeader(string titleText, string status, float width, Color? dot = null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical();
            string slashHex = NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
                ? "#8874ad"
                : NativeUiTheme.Hex(NativeUiTheme.InkDim);
            MenuEyebrow("QUB3  <color=" + slashHex + ">/</color>  PILOT MENU");
            GUILayout.Label(titleText, NativeMenuSkin.Title);
            var statusStyle = NativeFonts.ForText(NativeMenuSkin.Note, status);
            if (dot.HasValue)
            {
                GUILayout.BeginHorizontal();
                Rect mark = GUILayoutUtility.GetRect(8, 16, GUILayout.Width(8), GUILayout.Height(16));
                NativeMenuSkin.Fill(new Rect(mark.x, mark.y + 6, 8, 8), dot.Value);
                GUILayout.Label(status, statusStyle);
                GUILayout.EndHorizontal();
            }
            else GUILayout.Label(status, statusStyle);
            GUILayout.EndVertical();
            GUILayout.Space(16);
            GUILayout.BeginVertical(GUILayout.Width(Mathf.Min(250, width * .42f)));
            if (!game.Fatal && !hostFailed)
            {
                DrawPilotField();
                if (game.Matches.Finished == null)
                {
                    if (game.Playing)
                        MenuRowButton("resume", "Resume flying (Esc)", NativeMenuSkin.Primary, true, CloseMenu, GUILayout.Height(44));
                    else
                    {
                        bool canHub = session != null && session.Connected && game.Welcomed && !game.Matches.Leaving;
                        MenuRowButton("resume", "Fly to the Hub", NativeMenuSkin.Primary, canHub, () =>
                        {
                            if (game.Matches.Queued && !game.MatchControl("cancel"))
                                game.Session.Send(new JObject { ["t"] = "cancel" });
                            game.Session.Send(new JObject { ["t"] = "sector", ["s"] = "hub" });
                            ResetLeaveArm();
                            ResetInput();
                        }, GUILayout.Height(44));
                    }
                }
            }
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }

        static string NavCaption(string name, string sub, bool warn) =>
            "<b>" + name + "</b>\n<size=11><color="
            + NativeUiTheme.Hex(warn ? NativeUiTheme.Gold : NativeUiTheme.InkDim) + ">" + sub + "</color></size>";

        void OpenStationPage(int page)
        {
            if (game == null || !game.Welcomed || !game.Station.Supported || game.Fatal || hostFailed) return;
            bool canOpen = page == 5
                ? session != null && session.Connected && !CompetitiveMatchState.Arena(game.Sector) && game.Sector != "tut"
                : game.Docked && FlightControlsReady;
            if (!canOpen) return;
            CloseMenu();
            stationUI.ShowPage(page);
            if (!stationUI.Open) menu = true;
        }

        // Held d-pad / left stick pulses shared by the pilot menu, station and settings.
        public MenuPadPulse MenuPad { get; private set; }
        readonly MenuPadRepeat menuPadRepeat = new MenuPadRepeat();
        public bool PadSticksSwapped => settings != null && settings.Input.PadSwap;

        // Read every frame so the repeat clock stays current while menus open and close.
        void ReadMenuPad(Gamepad pad)
        {
            if (settings != null && settings.Capturing) menuPadRepeat.AwaitNeutral();
            bool up = false, down = false, left = false, right = false;
            var stick = Vector2.zero;
            if (pad != null)
            {
                var d = pad.dpad;
                up = d.up.isPressed || d.up.wasPressedThisFrame;
                down = d.down.isPressed || d.down.wasPressedThisFrame;
                left = d.left.isPressed || d.left.wasPressedThisFrame;
                right = d.right.isPressed || d.right.wasPressedThisFrame;
                // View is the chord modifier: a stick held with it is not menu movement.
                if (!pad.selectButton.isPressed)
                    stick = (PadSticksSwapped ? pad.rightStick : pad.leftStick).ReadValue();
            }
            MenuPad = menuPadRepeat.Step(up, down, left, right, stick.x, stick.y, Time.unscaledTimeAsDouble);
        }

        // Back from the Skills page when it was opened away from the dock.
        public void ReturnToMenu()
        {
            menu = true;
            menuFocusRequested = menuClearFocus = true;
            ResetOverlayInput();
        }

        // Live #menu .mnav (v32.0 Command Hub): 6 categorized tiles + live badges + utility strip.
        void DrawMenuNav(float width)
        {
            if (game.Fatal || hostFailed) return;
            bool docked = game.Docked && game.Station.Supported;
            bool station = docked && FlightControlsReady;
            bool online = game.Welcomed && !game.Fatal && !hostFailed && session != null && session.Connected;
            bool pilotSkills = online && game.Station.Supported
                && !CompetitiveMatchState.Arena(game.Sector) && game.Sector != "tut";
            bool commandOpenable = online && game.Playing && mmoPanel != null;

            // Live pilot telemetry strip (Callsign · Sector · Credits · Rank · Active Ration)
            var prof = game.Station.Profile;
            long credits = prof?["credits"] != null ? (long)prof["credits"] : 0;
            int rating5v5 = prof?["rating"] != null ? (int)prof["rating"] : 1000;
            int rating1v1 = prof?["solo"]?["rating"] != null ? (int)prof["solo"]["rating"] : 1000;
            int topRating = Math.Max(rating5v5, rating1v1);
            NativeMmoPanel.ResolveRankTier(topRating, out string tierName, out Color tierColor, out _, out _);
            int readyPlots = NativeMmoPanel.CountReadyBioPlots(game);
            int statPts = game.PilotProgression?["unspentStatPoints"] != null ? (int)game.PilotProgression["unspentStatPoints"] : 0;
            int claimableQuests = game.Quests != null ? game.Quests.ClaimableQuestCount : 0;
            string activeBuffName = (string)(game.BioState?["buff"] as JObject)?["name"];

            string telemetry = "<b>" + (game.Callsign ?? "PILOT") + "</b>"
                + "  ·  <color=" + NativeUiTheme.Hex(tierColor) + "><b>" + tierName.ToUpperInvariant() + "</b> (" + topRating + ")</color>"
                + "  ·  <color=" + NativeUiTheme.Hex(NativeUiTheme.Gold) + ">" + credits.ToString("N0") + " cr</color>"
                + "  ·  " + (docked ? "Docked at Hub" : FormatSectorName(game.Sector));
            if (!string.IsNullOrEmpty(activeBuffName))
                telemetry += "  ·  <color=" + NativeUiTheme.Hex(NativeUiTheme.Secondary) + ">Buff: " + activeBuffName + "</color>";
            MenuNote(telemetry);
            GUILayout.Space(4);

            string bioSub = readyPlots > 0
                ? readyPlots + " crop" + (readyPlots == 1 ? "" : "s") + " ready · Cook & Skim"
                : "Greenhouse, Cooking & Skim [J]";
            string pvpSub = game.Matches.Queued
                ? "IN QUEUE · Click to manage"
                : tierName + " " + topRating + " · 1v1, 5v5, Duels [L]";
            string pilotSub = statPts > 0
                ? statPts + " stat pt" + (statPts == 1 ? "" : "s") + " · Gear & Guild [G]"
                : claimableQuests > 0
                    ? claimableQuests + " quest" + (claimableQuests == 1 ? "" : "s") + " ready · Gear & Guild [G]"
                    : "Gear, Stats, Quests & Guild [G]";

            // Leave two clear lines even with a narrow deck. Keep the actionable
            // count or queue state; the header already shows rating and rank.
            bool compact = width < 780;
            if (compact)
            {
                bioSub = readyPlots > 0 ? readyPlots + " ready" : "Grow & cook";
                pvpSub = game.Matches.Queued ? "In queue" : "Matches";
                pilotSub = statPts > 0 ? statPts + " stat points" : claimableQuests > 0
                    ? claimableQuests + " ready" : "Gear & quests";
            }
            void Hangar(GUILayoutOption[] o) => MenuRowButton("hangar", NavCaption("Hangar", docked ? "Ship, guns & paint" : "Dock at Hub", !docked),
                NativeMenuSkin.Nav, station, () => OpenStationPage(1), o);
            void Workshop(GUILayoutOption[] o) => MenuRowButton("workshop", NavCaption("Workshop", docked ? (compact ? "Craft & trade" : "Craft · Hub Market · Exchange") : "Dock at Hub", !docked),
                NativeMenuSkin.Nav, station, () => OpenStationPage(2), o);
            void BioLab(GUILayoutOption[] o) => MenuRowButton("biolab", NavCaption("Bio-Lab [J]", bioSub, readyPlots > 0),
                NativeMenuSkin.Nav, commandOpenable, OpenBioLabFromMenu, o);
            void PvpHub(GUILayoutOption[] o) => MenuRowButton("pvphub", NavCaption("PvP Hub [L]", pvpSub, game.Matches.Queued),
                NativeMenuSkin.Nav, commandOpenable, OpenPvpHubFromMenu, o);
            void PilotCmd(GUILayoutOption[] o) => MenuRowButton("pilotcmd", NavCaption(compact ? "Pilot [G]" : "Pilot & Guild [G]", pilotSub, statPts > 0 || claimableQuests > 0),
                NativeMenuSkin.Nav, commandOpenable, OpenPilotGearFromMenu, o);
            void Skills(GUILayoutOption[] o) => MenuRowButton("skills", NavCaption(docked ? "Skills [6]" : "Career Skills", compact ? "Skills & perks" : "10 Skills · Combat, Bio & Trade", false),
                NativeMenuSkin.Nav, pilotSkills, () => OpenStationPage(5), o);

            // Same order for pointer, arrows and controller; one step from Resume to Settings.
            var quick = new[] { GUILayout.Width(Mathf.Floor(width / 3f) - 2), GUILayout.Height(38) };
            GUILayout.BeginHorizontal();
            MenuRowButton("settings", "Settings", NativeMenuSkin.Button, true, () => { settings.OpenPanel(); ResetOverlayInput(); }, quick);
            MenuRowButton("starmap", "Star Map", NativeMenuSkin.Button, online && game.Playing && starMap != null, () =>
            {
                CloseMenu();
                starMap.SetOpen(true, game);
            }, quick);
            MenuRowButton("cargo", "Cargo", NativeMenuSkin.Button, game.Playing, OpenCargo, quick);
            GUILayout.EndHorizontal();
            GUILayout.Space(6);

            if (width >= 560)
            {
                var three = new[] { GUILayout.Width(Mathf.Floor(width / 3f) - 2), GUILayout.Height(compact ? 66 : 56) };
                GUILayout.BeginHorizontal();
                Hangar(three); Workshop(three); BioLab(three);
                GUILayout.EndHorizontal();
                GUILayout.Space(4);
                GUILayout.BeginHorizontal();
                PvpHub(three); PilotCmd(three); Skills(three);
                GUILayout.EndHorizontal();
            }
            else
            {
                var two = new[] { GUILayout.Width(Mathf.Floor(width / 2f) - 2), GUILayout.Height(66) };
                GUILayout.BeginHorizontal(); Hangar(two); Workshop(two); GUILayout.EndHorizontal();
                GUILayout.Space(3);
                GUILayout.BeginHorizontal(); BioLab(two); PvpHub(two); GUILayout.EndHorizontal();
                GUILayout.Space(3);
                GUILayout.BeginHorizontal(); PilotCmd(two); Skills(two); GUILayout.EndHorizontal();
            }

            GUILayout.Space(6);
            var utilOpt = new[] { GUILayout.Width(Mathf.Floor(width / 2f) - 2), GUILayout.Height(34) };
            GUILayout.BeginHorizontal();
            MenuRowButton("board", "Leaderboards", NativeMenuSkin.Button, HumanBoardAvailable, OpenHumanBoard, utilOpt);
            MenuRowButton("guide", "Pilot Guide", NativeMenuSkin.Button, pilotGuide != null, OpenPilotGuide, utilOpt);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            MenuNote(DeckControlHint(docked));
        }

        string DeckControlHint(bool docked)
        {
            string gear = InputCardHint("gear");
            return docked
                ? $"After closing · [1]–[6] Services · [J] Bio-Lab · [L] PvP · [M] Map · [{gear}] Gear"
                : $"After closing · [J] Bio-Lab · [L] PvP · [G] Command · [M] Map · [{gear}] Gear";
        }

        static string FormatSectorName(string s)
        {
            switch (s)
            {
                case "hub": return "QUB3 Hub";
                case "greenhouse": return "Greenhouse";
                case "gravlab": return "Gravity Test Range";
                case "quarry": return "Haven Sanctuary";
                case "haven": return "Solara Belt";
                case "drift": return "The Drift";
                case "ember": return "Ember Rift";
                case "ashen": return "Ashen Reach";
                case "void": return "Void Expanse";
                case "rim": return "Black Rim";
                case "tut": return "Flight School";
                case "duel": return "1v1 Arena";
                case "arena": return "5v5 Arena";
                default: return string.IsNullOrEmpty(s) ? "Deep Space" : s;
            }
        }

        // ---------------------------------------------------------------- fly together

        bool soloOpen, duelOpen, arenaOpen, partyOpen;
        bool soloWasQueued, arenaWasQueued, hadOffer, hadParty;
        string partyCodeEntry = "";

        void DrawSummary(string id, string name, string hint, bool open)
        {
            var rect = MenuRowButton(id, (open ? "−  " : "+  ") + name, NativeMenuSkin.Summary, true,
                () => ToggleAccordion(id));
            if (Event.current.type == EventType.Repaint)
            {
                var style = NativeFonts.ForText(NativeMenuSkin.Note, hint);
                var old = style.alignment;
                style.alignment = TextAnchor.MiddleRight;
                GUI.Label(new Rect(rect.x, rect.y, rect.width - 14, rect.height), hint, style);
                style.alignment = old;
            }
        }

        void ToggleAccordion(string id)
        {
            if (id == "solo") soloOpen = !soloOpen;
            else if (id == "duel") duelOpen = !duelOpen;
            else if (id == "arena") arenaOpen = !arenaOpen;
            else if (id == "party") partyOpen = !partyOpen;
        }

        // Source lobbyStatus/renderParty/renderDuels open the section that needs attention once.
        void OpenForAttention()
        {
            var state = game.Matches;
            bool solo = state.Queued && state.QueueMode == "solo", team = state.Queued && !solo;
            bool offer = state.Challenge != null, party = game.Social.Code != null;
            if (solo && !soloWasQueued) soloOpen = true;
            if (team && !arenaWasQueued) arenaOpen = true;
            if (offer && !hadOffer) duelOpen = true;
            if (party && !hadParty) partyOpen = true;
            soloWasQueued = solo; arenaWasQueued = team; hadOffer = offer; hadParty = party;
        }

        void DrawFlyTogether()
        {
            if (game.Fatal || hostFailed || session == null || !session.Connected) return;
            var state = game.Matches;
            bool competitive = game.CompetitiveSupported;
            if (competitive && (state.InMatch || state.Finished != null)) return;
            if (!competitive && !game.Social.Supported) return;
            OpenForAttention();
            GUILayout.Label("Fly together", NativeMenuSkin.Heading);
            MenuNote("Choose your next challenge");
            bool queueSector = game.Sector == "hub" || game.Sector == "haven"
                || game.Sector == "drift" || game.Sector == "rim";
            bool queueLobby = competitive && queueSector && game.Playing && game.LocalAlive && game.World.Ready
                && state.PendingAction == null;
            bool hubLobby = queueLobby && game.Sector == "hub";
            if (competitive)
            {
                if (!queueSector) MenuNote("Fly to the Hub to queue or challenge.");
                if (state.PendingAction != null) DrawPendingRequest();
                DrawSolo(queueLobby);
                DrawDuels(hubLobby);
                DrawArena(queueLobby, hubLobby);
            }
            if (game.Social.Supported)
            {
                DrawParty();
                if (socialPanel != null)
                    MenuRowButton("chat-party", "Chat & Party", NativeMenuSkin.Button,
                        !busy && game.Welcomed, OpenSocialFullPanel);
            }
        }

        void OpenSocialFullPanel()
        {
            if (socialPanel == null || busy || game == null || game.Fatal || hostFailed || !game.Welcomed
                || !game.Social.Supported || session == null || !session.Connected
                || SettingsOpen || (stationUI?.Open ?? false) || (riskPanel?.OwnsInput ?? false)) return;
            menuTextFocused = false;
            menuClearFocus = true;
            GUIUtility.keyboardControl = 0;
            if (accounts.Current == NativeAccountUI.Form.Password)
                accounts.Switch(NativeAccountUI.Form.SignIn);
            socialPanel.OpenFullPanel();
            NeutralizeFeedbackInput();
        }

        void DrawPendingRequest()
        {
            var state = game.Matches;
            // Only the accepted lobby/offer/match supplies queue, duel and outcome facts.
            MenuNote("Please wait…");
            if (!state.PendingTimedOut(Clock.Milliseconds / 1000.0)) return;
            if (game.MatchPendingCanRetry)
            {
                MenuNote("No confirmation yet. You may retry this request once.");
                MenuRowButton("retry", "RETRY REQUEST", NativeMenuSkin.Button, true, () => game.MatchControl("retry"));
            }
            else MenuNote("No confirmed reply. Wait or reconnect; nothing was granted locally.");
        }

        void DrawSolo(bool lobby)
        {
            DrawSummary("solo", "Ranked 1v1", "Humans only", soloOpen);
            if (!soloOpen) return;
            var state = game.Matches;
            bool queued = state.Queued && state.QueueMode == "solo";
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuNote("First to 5 kills · 5-minute limit · base ship stats. Waits for a real opponent, however long it takes. No bots, including after a disconnect. Leaving forfeits the match.");
            string line = DuelPresentation.SoloLine(game.Station.GuideProfile);
            if (line != null) MenuNote(line);
            if (queued)
            {
                MenuRowButton("solo-queue", "Cancel 1v1 search", NativeMenuSkin.Primary, state.PendingAction == null,
                    () => game.MatchControl("cancel"));
                MenuNote("Waiting for a human opponent · no bots or countdown");
            }
            else MenuRowButton("solo-queue", "Find human opponent", NativeMenuSkin.Primary,
                lobby && !state.Queued && !MatchLoadoutPreview.SoloBlocked(game.Social.Members.Count),
                () => game.MatchControl("queue", "solo"));
            GUILayout.EndVertical();
        }

        void DrawDuels(bool lobby)
        {
            DrawSummary("duel", "Hub duels", "Challenge a pilot", duelOpen);
            if (!duelOpen) return;
            var state = game.Matches;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuNote("Both pilots must accept the fight. Private arena · first to 3 kills · 3-minute limit · base stats · no bots, rating, rewards or item loss.");
            var offer = state.Challenge;
            if (offer != null)
            {
                MenuNote(DuelPresentation.OfferLine(offer.Incoming, offer.From, offer.To,
                    DuelPresentation.SecondsLeft(offer.Expires, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())));
                GUILayout.BeginHorizontal();
                if (offer.Incoming)
                    MenuRowButton("duel-accept", "Accept duel", NativeMenuSkin.Primary, state.PendingAction == null,
                        () => game.MatchControl("duelaccept"));
                MenuRowButton("duel-decline", offer.Incoming ? "Decline" : "Cancel challenge", NativeMenuSkin.Button,
                    state.PendingAction == null, () => game.MatchControl("duelcancel"));
                GUILayout.EndHorizontal();
            }
            if (game.Sector != "hub") MenuNote("Fly to the Hub to challenge another pilot.");
            else
            {
                var rows = DuelPresentation.PilotRows(game.Social.HubPilots, offer != null, state.Queued);
                if (rows.Count == 0) MenuNote("No other pilots in the Hub yet.");
                foreach (var row in rows)
                {
                    int pilot = row.Id;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(row.Name, NativeFonts.ForText(GUI.skin.label, row.Name));
                    MenuRowButton("duel-" + pilot, row.Label, NativeMenuSkin.Button, lobby && row.Enabled,
                        () => game.MatchControl("duelchallenge", pilot: pilot), GUILayout.Width(110));
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndVertical();
        }

        void DrawArena(bool lobby, bool hubLobby)
        {
            DrawSummary("arena", "Arena", "5v5 dogfights", arenaOpen);
            if (!arenaOpen) return;
            var state = game.Matches;
            bool queued = state.Queued && state.QueueMode != "solo";
            int party = game.Social.Members.Count;
            bool follower = MatchLoadoutPreview.Follower(party, game.Social.Leader);
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuNote("Rating requires at least 2 human pilots on each team. Smaller groups play an unranked skirmish with bots and practice rewards.");
            string partyNote = MatchLoadoutPreview.PartyNote(party, game.Social.Leader);
            if (partyNote != null) MenuNote(partyNote);
            GUILayout.BeginHorizontal();
            DrawMode("any", "Any mode");
            DrawMode("tdm", "Deathmatch");
            DrawMode("dom", "Domination");
            GUILayout.EndHorizontal();
            if (queued)
            {
                MenuRowButton("arena-queue", "Cancel search", NativeMenuSkin.Button, state.PendingAction == null,
                    () => game.MatchControl("cancel"));
                MenuNote(MatchLoadoutPreview.LobbyMessage(state.QueueMode, state.QueueCount, state.QueueSeconds)
                    + ". Rating needs 2 humans per team; otherwise an unranked skirmish.");
            }
            else MenuRowButton("arena-queue", "Find arena match", NativeMenuSkin.Button,
                lobby && !state.Queued && !follower, () => game.MatchControl("queue", matchPanel.Mode));
            MenuRowButton("practice", "Instant practice vs bots", NativeMenuSkin.Button,
                hubLobby && !state.Queued && !follower,
                () => game.MatchControl("practice", matchPanel.Mode == "dom" ? "dom" : "tdm"));
            if (game.Sector != "hub") MenuNote("Return to the Hub for practice vs bots.");
            DrawRankCard(game.Station.GuideProfile);
            GUILayout.EndVertical();
        }

        void DrawMode(string mode, string caption)
        {
            MenuRowButton("mode-" + mode, matchPanel.Mode == mode ? "● " + caption : caption, NativeMenuSkin.Button,
                true, () => matchPanel.Mode = mode);
        }

        // Source #rankcard: accepted profile numbers only; absent fields draw nothing.
        void DrawRankCard(JObject profile)
        {
            if (profile?["rating"]?.Type != JTokenType.Integer) return;
            long rating = (long)profile["rating"];
            if (rating < 0 || rating > 100000) return;
            long Count(string key) => profile[key]?.Type == JTokenType.Integer ? (long)profile[key] : 0;
            GUILayout.Label(ArenaPresentation.Tier((int)rating), NativeMenuSkin.Heading);
            long draws = Count("d");
            MenuNote(rating.ToString(CultureInfo.InvariantCulture) + " rating · " + Count("w") + "W " + Count("l") + "L"
                + (draws > 0 ? " " + draws + "D" : "") + " · " + Count("credits") + " cr");
            // Live _client.js renderMenu: pct = (rating - tierFloor) / (nextFloor - tierFloor) * 100.
            int floor = rating >= 1700 ? 1700 : rating >= 1500 ? 1500 : rating >= 1300 ? 1300 : rating >= 1100 ? 1100 : 0;
            int next = rating < 1100 ? 1100 : rating < 1300 ? 1300 : rating < 1500 ? 1500 : rating < 1700 ? 1700 : 0;
            double pct = next == 0 ? 100 : (rating - floor) * 100.0 / (next - floor);
            Rect bar = GUILayoutUtility.GetRect(0, 8, GUILayout.ExpandWidth(true));
            Color tierColor;
            if (!ColorUtility.TryParseHtmlString(HumanLeaderboardSnapshot.TierColor(rating), out tierColor))
                tierColor = Color.white;
            Color previous = GUI.color;
            GUI.color = NativeUiTheme.WithAlpha(NativeUiTheme.CockpitTrack, 1f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = tierColor;
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * (float)(Math.Max(0, Math.Min(100, pct)) / 100.0), bar.height),
                Texture2D.whiteTexture);
            GUI.color = previous;
            MenuNote(next == 0 ? "Top tier" : (next - rating) + " to " + ArenaPresentation.Tier(next));
            // Live renderMenu #pilotsk: Mining/Hauling levels and vault ore counts (ORES in shared.js).
            long Skill(string key) => profile["skills"]?[key]?.Type == JTokenType.Integer ? (long)profile["skills"][key] : 0;
            int mining = Qub3.Native.FishingPolicy.FishingCatalog.LevelOf(Math.Max(0, Skill("mining")));
            int hauling = Qub3.Native.FishingPolicy.FishingCatalog.LevelOf(Math.Max(0, Skill("hauling")));
            var vault = profile["vault"] as JObject;
            string[] ores = { "ferrite", "lumen", "pyrene", "qubite" };
            string stock = string.Join(", ", Array.ConvertAll(ores, k =>
                (vault?[k]?.Type == JTokenType.Integer ? (long)vault[k] : 0).ToString(CultureInfo.InvariantCulture)
                + " " + char.ToUpperInvariant(k[0]) + k.Substring(1)));
            MenuNote("Mining " + mining + " · Hauling " + hauling + " · Vault: " + stock);
        }

        void DrawParty()
        {
            DrawSummary("party", "Fly with friends", "Party", partyOpen);
            if (!partyOpen) return;
            var social = game.Social;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            if (social.Code == null)
            {
                MenuNote("Fly with friends: same team in ranked and practice");
                GUILayout.BeginHorizontal();
                MenuRowButton("party-create", "Create party", NativeMenuSkin.Button, true,
                    () => game.SendSocial("pcreate"));
                bool submit = SubmitKey("menuPartyCode");
                GUI.SetNextControlName("menuPartyCode");
                partyCodeEntry = GUILayout.TextField(partyCodeEntry, 5,
                    NativeFonts.ForText(GUI.skin.textField, partyCodeEntry), GUILayout.Width(86), GUILayout.Height(34))
                    .ToUpperInvariant();
                bool ready = partyCodeEntry.Trim().Length == 5;
                MenuRowButton("party-join", "Join", NativeMenuSkin.Button, ready,
                    () => game.SendSocial("pjoin", partyCodeEntry.Trim()), GUILayout.Width(70));
                if (submit && ready) game.SendSocial("pjoin", partyCodeEntry.Trim());
                GUILayout.EndHorizontal();
            }
            else
            {
                MenuNote("Party code. Share it with a friend:");
                string code = social.Code;
                GUILayout.BeginHorizontal();
                GUILayout.Label(code, NativeFonts.ForText(NativeMenuSkin.Heading, code));
                MenuRowButton("party-copy", "Copy code", NativeMenuSkin.Button, true,
                    () => GUIUtility.systemCopyBuffer = code, GUILayout.Width(110));
                GUILayout.EndHorizontal();
                MenuNote("Your friend enters it under Fly with friends.");
                foreach (var member in social.Members)
                {
                    string summary = (member.Leader ? "★ " : "") + member.Name + " · " + NativeSocial.HullLabel(member.Hull)
                        + " · " + member.Rating + (member.Busy.Length > 0 ? " · " + member.Busy : "");
                    MenuNote(summary);
                }
                MenuRowButton("party-leave", "Leave party", NativeMenuSkin.Button, true,
                    () => game.SendSocial("pleave"));
            }
            GUILayout.EndVertical();
        }

        // ---------------------------------------------------------------- latest update

        Vector2 changelogScroll;

        void DrawLatestUpdate()
        {
            if (game.Fatal || hostFailed) return;
            var label = NativeMenuSkin.Note;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuEyebrow(MenuParity.ChangelogDate);
            GUILayout.Label("Latest update", NativeMenuSkin.Heading);
            MenuNote("Dispatches from the Hub.");
            changelogScroll = GUILayout.BeginScrollView(changelogScroll, false, false,
                GUIStyle.none, NativeMenuSkin.Skin.verticalScrollbar,
                GUILayout.Height(Mathf.Clamp(Screen.height * .34f, 140, 340)));
            changelogScroll.x = 0f;
            foreach (var entry in MenuParity.Changelog)
            {
                GUILayout.Space(6);
                GUILayout.Label("<b><color=" + NativeUiTheme.Hex(NativeUiTheme.InkBright) + ">" + entry[0] + "</color></b>\n" + entry[1], label);
            }
            GUILayout.Space(8);
            MenuNote("Your progress is preserved. Use Feedback to report bugs, confusing instructions or performance issues.");
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.Space(10);
            DrawDevNotes();
        }

        // Server to-do list (browser renderTodo). Items are plain text; done items are dimmed
        // because IMGUI strike-through would need rich text. The list is hidden when empty.
        void DrawDevNotes()
        {
            var notes = MenuDevNotesStore.Current;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuRowButton("devnotes", (devNotesOpen ? "− " : "+ ") + "Development notes",
                NativeMenuSkin.Button, true, () => devNotesOpen = !devNotesOpen);
            if (devNotesOpen)
            {
                if (notes.Visible)
                {
                    GUILayout.Label(notes.Title, NativeMenuSkin.Heading);
                    if (notes.Sub.Length > 0) MenuNote(notes.Sub);
                    GUILayout.Space(6);
                    foreach (var item in notes.Items)
                    {
                        var previous = GUI.color;
                        if (item.Value) GUI.color = new Color(previous.r, previous.g, previous.b, previous.a * .45f);
                        MenuNote(item.Key);
                        GUI.color = previous;
                    }
                    GUILayout.Space(8);
                }
                MenuNote(MenuParity.ThanksNote);
            }
            GUILayout.EndVertical();
        }

        void DrawPinnedOrderCard()
        {
            if (hostFailed || game.Fatal || stationUI == null) return;
            if (stationUI.Open) { hiddenGoalPilot = null; hiddenGoalText = null; }
            var profile = game.Station.GuideProfile ?? game.Station.Profile;
            if (profile == null) return;
            string goalText = stationUI.PinnedGoalText(game.Docked, profile);
            if (string.IsNullOrEmpty(goalText)) return;
            if (game.PilotId == hiddenGoalPilot && goalText == hiddenGoalText) return;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuEyebrow("Pinned buy order");
            GUILayout.Label(goalText, NativeFonts.ForText(NativeMenuSkin.Note, goalText));
            bool docked = game.Docked && game.Station.Supported && FlightControlsReady;
            GUILayout.BeginHorizontal();
            MenuRowButton("reviewgoal", docked ? "Review order at Exchange" : "Dock at Hub to review order",
                NativeMenuSkin.Button, docked, () =>
                {
                    if (!docked) return;
                    CloseMenu();
                    stationUI.OpenPinnedExchange();
                    if (!stationUI.Open) menu = true;
                });
            MenuRowButton("cleargoal", "Unpin", NativeMenuSkin.Button, true, () =>
            {
                stationUI.UnpinGoal();
                hiddenGoalPilot = game.PilotId;
                hiddenGoalText = goalText;
            }, GUILayout.Width(80));
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        void DrawProjectsCard()
        {
            if (hostFailed || game.Fatal || !game.Station.Supported) return;
            var profile = game.Station.GuideProfile ?? game.Station.Profile;
            if (profile == null) return;
            var snapshot = NativeProjectLicenses.Snapshot(StationUI.Catalog, profile);
            if (!snapshot.Available) return;
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            MenuRowButton("projects", (projectsMenuOpen ? "− " : "+ ") + "Your first ship license · Choose a project",
                NativeMenuSkin.Button, true, () => projectsMenuOpen = !projectsMenuOpen);
            if (projectsMenuOpen)
            {
                MenuNote("Finish any one project to choose an Interceptor or Frigate permanently. Try both in the Hangar first. One license per pilot.");
                bool canMutate = game.Docked && game.Station.Supported && FlightControlsReady;
                if (!canMutate && !snapshot.Done)
                    MenuNote("Dock at Hub to pin a project or claim a ship license.");
                if (snapshot.Done)
                    MenuNote(snapshot.DoneMessage);
                else
                {
                    foreach (var card in snapshot.Cards)
                    {
                        GUILayout.Label(card.Name, NativeFonts.ForText(NativeMenuSkin.Heading, card.Name));
                        MenuNote(card.Where + " · " + card.Risk);
                        MenuNote(card.Text);
                        foreach (var counter in card.Counters) MenuNote(counter.Caption);
                        var projectCard = card;
                        MenuRowButton("menu_project_" + projectCard.Key, projectCard.Caption, NativeMenuSkin.Button, canMutate, () =>
                        {
                            if (canMutate && game != null && snapshot.TryProjectIntent(projectCard.Key, out var intent))
                                game.Service(intent, Time.realtimeSinceStartupAsDouble);
                        });
                    }
                    if (snapshot.HasCompleted)
                    {
                        MenuNote("Choose your one permanent ship license:");
                        foreach (var choice in snapshot.Choices)
                        {
                            var licenseChoice = choice;
                            MenuRowButton("menu_license_" + licenseChoice.Hull, licenseChoice.Caption, NativeMenuSkin.Button,
                                canMutate && licenseChoice.Enabled, () =>
                                {
                                    if (canMutate && game != null && snapshot.TryLicenseIntent(licenseChoice.Hull, out var intent))
                                        game.Service(intent, Time.realtimeSinceStartupAsDouble);
                                });
                        }
                        if (snapshot.RewardsUnavailable)
                            MenuNote("Rewards temporarily unavailable. Your progress is saved.");
                    }
                }
            }
            GUILayout.EndVertical();
        }

        void DrawMinimalPauseMenu(GUIStyle small, GUIStyle title)
        {
            MenuEyebrow("QUB3  /  PAUSED");
            string dotTag = "<color=" + NativeUiTheme.Hex(NativeUiTheme.Accent) + ">.</color>";
            string pauseTitle = game.Sector == "tut"
                ? "SAFE FLIGHT LESSON" + dotTag
                : (ArenaPresentation.ModeName(game.Matches.Mode ?? game.Sector) ?? "MATCH PAUSED") + dotTag;
            GUILayout.Label(pauseTitle, NativeFonts.ForText(title, pauseTitle));
            string note = sourceNotices?.MenuNotice ?? ConnectionStatusLine(out _);
            if (!string.IsNullOrEmpty(note))
                GUILayout.Label(note, NativeFonts.ForText(PlainText(small), note));
            GUILayout.Space(8);
            MenuRowButton("resume", "Resume flying (Esc)", NativeMenuSkin.Primary, true, CloseMenu, GUILayout.Height(44));
            MenuRowButton("settings", "Settings", NativeMenuSkin.Button, true, () => { settings.OpenPanel(); ResetOverlayInput(); });
            if (pilotGuide != null && game.Sector != "tut")
                MenuRowButton("pilot-guide", "Pilot Guide (5-Step Briefing)", NativeMenuSkin.Button, true, OpenPilotGuide);
            if (game.Sector == "tut")
                DrawFlightSchool();
            else
            {
                matchPanel.Row = (id, caption, act) => MenuRowButton(id, caption, NativeMenuSkin.Button, true, act);
                if (game.CompetitiveSupported && game.Matches.InMatch)
                    matchPanel.Draw(game);
            }
            DrawMenuQueueAndLeave(small);
            GUILayout.Space(8);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Esc  Return to flight", small);
            GUILayout.FlexibleSpace();
            MenuRowButton("reconnect", "Reconnect to same pilot", NativeMenuSkin.Link, true, Reconnect);
            GUILayout.EndHorizontal();
        }

        // ---------------------------------------------------------------- footer

        // Live footer (Feedback, Sign out) plus native-only rows. Reconnect stays LAST so one Up
        // press from Resume reaches recovery.
        void DrawMenuFooter()
        {
            GUILayout.Space(12);
            NativeMenuSkin.Fill(GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true)), NativeMenuSkin.Line);
            GUILayout.BeginHorizontal();
            if (!game.Fatal && !hostFailed && session != null && session.Connected)
                MenuRowButton("feedback", "Feedback", NativeMenuSkin.Link, !busy, OpenFeedback);
            MenuRowButton("quit", "Quit to desktop", NativeMenuSkin.Link, true, Application.Quit);
            MenuRowButton("signout", "Sign out", NativeMenuSkin.Link, !busy, SignOut);
            GUILayout.FlexibleSpace();
            if (game.Playing && game.Matches.Finished == null && !game.Fatal && !hostFailed)
                GUILayout.Label("Esc  Return to flight", NativeMenuSkin.Note);
            GUILayout.EndHorizontal();
            if (!game.Fatal && !hostFailed)
            {
                if (game.Playing && game.Matches.Finished == null)
                {
                    GUILayout.Space(8);
                    MenuRowButton("unstuck", game.Sector == "greenhouse" ? "Unstuck / Return to Hub" : "Unstuck ship",
                        NativeMenuSkin.Button, game.CanRequestUnstuck, () => game.RequestUnstuck(),
                        GUILayout.Height(38), GUILayout.ExpandWidth(true));
                    if (!string.IsNullOrEmpty(game.UnstuckFeedback))
                        MenuNote(game.UnstuckFeedback);
                    else if (game.Sector == "greenhouse")
                        MenuNote("Returns you to the Hub if the Greenhouse berth traps you. Your hold stays aboard.");
                    else if (game.Matches.Queued || game.Matches.PendingAction != null)
                        MenuNote("Finish your match search before using Unstuck.");
                    else if (game.Sector == "rim" || game.Sector == "crucible" || game.Sector == "strike")
                        MenuNote("Unstuck is unavailable in PvP and Warfront sectors.");
                    else
                        MenuNote("Moves to a safe sector entry. Cargo and damage stay; combat blocks it. 5-minute cooldown.");
                }
                GUILayout.BeginHorizontal();
                MenuRowButton("camera", view.CockpitPreference ? "Chase camera" : "Cockpit camera", NativeMenuSkin.Link, true, () =>
                {
                    settings.SetCockpit(!view.CockpitPreference);
                    if (game.Playing && game.Matches.Finished == null && !game.Fatal && !hostFailed)
                        CloseMenu();
                });
                if (accounts.Current != NativeAccountUI.Form.Password)
                    MenuRowButton("password", "Change password", NativeMenuSkin.Link, true,
                        () => accounts.Switch(NativeAccountUI.Form.Password));
                MenuRowButton("reconnect", "Reconnect to same pilot", NativeMenuSkin.Link, true, Reconnect);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
        }
    }
}
