using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    public sealed partial class NativeApp
    {
        enum PilotEntry { None, Setup, Dock, Deck, Hangar, Dashboard }
        PilotEntry pilotEntry;
        Game studioOwner;
        int studioGeneration, studioRevision, studioClosedFrame = -1;
        string studioPilot, studioCid, studioError;
        NativePilotStudio studio;
        NativePilotStudio.Intent studioClick;
        double quietDockSince = -1;

        // StationUI.Update runs later. A closing B/Return must not also dismiss the
        // parent, re-open the creator or activate a newly exposed station button.
        internal bool StudioOwnsInput => studio != null || Time.frameCount == studioClosedFrame;
        bool StudioSession => game != null && !busy && !hostFailed && !game.Fatal && game.Welcomed
            && session != null && session == game.Session && session.Connected && session.Generation == game.Generation
            && !accountNeedsNaming && game.NameConfirmed && !game.NameRequired && game.PilotId != null
            && game.Station.PilotSupported;
        bool StudioCurrent => StudioSession && studioOwner == game && studioGeneration == game.Generation
            && studioPilot == game.PilotId && (pilotEntry == PilotEntry.Setup
                ? !game.Playing && game.PilotSetupRequired
                : FlightControlsReady && game.LocalAlive && game.Docked);

        // Queue only the entry point. Resolve the authoritative look, hull and entitlements
        // in the following Update after Pump, never from a previous IMGUI Layout.
        void RequestStudio(PilotEntry entry)
        {
            if (!StudioSession || pilotEntry != PilotEntry.None) return;
            studioOwner = game;
            studioGeneration = game.Generation;
            studioPilot = game.PilotId;
            pilotEntry = entry;
        }

        internal void RequestHangarStudio(bool dashboard) =>
            RequestStudio(dashboard ? PilotEntry.Dashboard : PilotEntry.Hangar);

        void RetirePilotStudio()
        {
            // A disconnect or forced world change can also happen mid-click.
            if (studio != null) GUIUtility.hotControl = GUIUtility.keyboardControl = 0;
            studio?.Dispose();
            studio = null;
            studioOwner = null;
            studioClick = NativePilotStudio.Intent.None;
            studioPilot = studioCid = studioError = null;
            pilotEntry = PilotEntry.None;
            quietDockSince = -1;
        }

        void ExitPilotStudio()
        {
            bool setup = pilotEntry == PilotEntry.Setup;
            // Later is scoped to this sign-in. It neither confirms a default nor suppresses
            // the next sign-in's offer. A new Game always starts from its own welcome.
            if (!studio.Dashboard) game.OfferPilotSetup = false;
            RetirePilotStudio();
            studioClosedFrame = Time.frameCount;
            menuPadRepeat.AwaitNeutral();
            if (menu) menuFocusRequested = menuClearFocus = true;
            if (setup) game.ContinueAfterPilotSetup();
        }

        bool QuietDock(Keyboard k, Gamepad pad)
        {
            // A resumed live ship keeps the stick. Wait for an idle dock, never interrupt
            // an existing guide, a service, the menu, free flight or manual camera input.
            var mouse = Mouse.current;
            return game.OfferPilotSetup && game.Docked && game.LocalAlive && !game.Station.PilotConfirmed
                && FlightControlsReady && focused && !appPaused && !menu && !stationUI.Open
                && !game.Matches.Queued && game.Matches.PendingAction == null && game.Matches.Finished == null
                && (!freecam.Active || dockedFreecam) && GUIUtility.hotControl == 0
                && k?.anyKey.isPressed != true && mouse?.leftButton.isPressed != true
                && mouse?.rightButton.isPressed != true && (mouse == null || mouse.scroll.ReadValue().sqrMagnitude == 0)
                && (pad == null || (System.Array.IndexOf(NativeFlightInput.PadButtons(pad), true) < 0
                    && pad.leftStick.ReadValue().sqrMagnitude < .05f
                    && pad.rightStick.ReadValue().sqrMagnitude < .05f));
        }

        bool UpdatePilotStudio(Keyboard k, Gamepad pad, double now, bool blocked)
        {
            if (!StudioSession || blocked || SettingsOpen || humanBoards.Opened || feedback.Draft.Open
                || (socialPanel?.OwnsInput ?? false) || (salvageView?.Open ?? false)
                || StarMapOpen || MmoOpen || PilotGuideOpen)
            {
                if (pilotEntry != PilotEntry.None) RetirePilotStudio();
                quietDockSince = -1;
                return false;
            }
            if (pilotEntry == PilotEntry.None)
            {
                if (game.PilotSetupRequired && !game.Playing) RequestStudio(PilotEntry.Setup);
                else if (!QuietDock(k, pad)) { quietDockSince = -1; return false; }
                else
                {
                    if (quietDockSince < 0) quietDockSince = now;
                    if (now - quietDockSince < .75) return false;
                    RequestStudio(PilotEntry.Dock);
                }
            }
            bool hangar = pilotEntry == PilotEntry.Hangar || pilotEntry == PilotEntry.Dashboard;
            if (!StudioCurrent || (hangar && !stationUI.Open) || (pilotEntry == PilotEntry.Deck && !menu))
            {
                RetirePilotStudio();
                return false;
            }
            var station = game.Station;
            if (studio == null)
            {
                var profile = station.GuideProfile;
                string hull = pilotEntry == PilotEntry.Dashboard ? (string)(profile?["lo"] as JObject)?["hull"] : null;
                if (pilotEntry == PilotEntry.Dashboard && string.IsNullOrEmpty(hull))
                {
                    RetirePilotStudio();
                    return false;
                }
                string ship = hull == null ? null : (string)StationUI.Catalog?["HULLS"]?[hull]?["name"];
                studio = new NativePilotStudio(profile, hull, ship) { Callsign = game.Callsign };
                studioRevision = station.Revision;
                if (dockedFreecam) { freecam.Stop(); dockedFreecam = false; }
                ForgetMenuRows();
                menuPadRepeat.AwaitNeutral();
                GUIUtility.keyboardControl = GUIUtility.hotControl = 0;
                ReleasePointerCapture();
                ResetInput();
                game.SkillEdges.Clear();
                return true; // login, naming or the launcher press is not a creator action
            }
            if (station.Revision != studioRevision)
            {
                var profile = station.GuideProfile;
                if (studio.Dashboard && (string)(profile?["lo"] as JObject)?["hull"] != studio.Hull)
                {
                    ExitPilotStudio(); // a new active hull requires a new explicit selection
                    return true;
                }
                studio.Refresh(profile);
                studioRevision = station.Revision;
            }
            if (studioCid != null && !station.PendingRequest && !station.RecoveryRequired)
            {
                // Only a completed command plus the matching authoritative profile counts.
                bool applied = !station.CommandError && (studio.Dashboard
                    ? station.Dashboard(studio.Hull) == studio.Figure
                    : station.PilotConfirmed && station.PilotLook == studio.Look);
                studioCid = null;
                if (applied && !studio.Dashboard) { ExitPilotStudio(); return true; }
                studioError = applied ? null : "Not saved. Check your selection and try again.";
            }
            studio.Saving = studioCid != null && !station.RecoveryRequired;
            studio.Blocked = station.PendingRequest || station.PendingTrade || station.RecoveryRequired;
            studio.Message = station.RecoveryRequired ? "No reply. Reconnect to check your changes."
                : studio.Blocked ? "Waiting for the station…" : studioError;
            var action = studioClick;
            studioClick = NativePilotStudio.Intent.None;
            if (!focused || appPaused) return true;
            // A mouse Save belongs to the preview it was clicked on. Do not also
            // apply a simultaneous stick repeat to the draft before submitting it.
            if (action == NativePilotStudio.Intent.None)
                action = flightInput.PadInputReady ? studio.Navigate(k, pad, MenuPad) : studio.Navigate(k, null, default);
            if (action == NativePilotStudio.Intent.Back || NativePilotStudio.BackPressed(k, pad))
                ExitPilotStudio();
            else if (action == NativePilotStudio.Intent.Save && studio.CanSave)
            {
                var request = studio.Dashboard
                    ? new JObject { ["t"] = "equipDashboard", ["hull"] = studio.Hull, ["id"] = studio.Figure }
                    : new JObject { ["t"] = "setPilot", ["look"] = studio.Look };
                if (game.Service(request, now))
                {
                    studioCid = station.PendingCid;
                    studio.Saving = true;
                    studioError = null;
                }
                else studioError = "Not sent. Check your connection and try again.";
            }
            return true;
        }

        void DrawPilotStudio()
        {
            if (studio == null || !StudioCurrent) return;
            var action = studio.Draw();
            if (action != NativePilotStudio.Intent.None) studioClick = action;
        }
    }
}
