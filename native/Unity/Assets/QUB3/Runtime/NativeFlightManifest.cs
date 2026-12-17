using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Host draws while the deck owns input. Register actions now, then validate
    // again on activation; local rendering never grants station or cargo state.
    public sealed class NativeFlightManifest
    {
        readonly FlightManifestPresentation presentation = new FlightManifestPresentation();
        public void Clear() => presentation.Clear();

        static void Label(string text, GUIStyle style) =>
            GUILayout.Label(text, NativeFonts.ForText(style, text));

        public bool Draw(Game game, JObject catalog, Action<FlightManifestPresentation.Intent> onReceipt,
            Action<string, string, bool, Action> rowButton)
        {
            if (game == null) { Clear(); return false; }
            RemoteShip own = null;
            bool acceptedOwn = game.Ships.TryGetValue(game.You, out own)
                && game.IsAdmittedOwnActor(own);
            bool inSector = game.Welcomed && game.Playing && game.Session.Connected && !game.Fatal
                && game.Generation == game.Session.Generation
                && !string.IsNullOrEmpty(game.Sector) && !CompetitiveMatchState.Arena(game.Sector)
                && acceptedOwn;
            var view = presentation.Update(game.PilotId, game.Generation,
                inSector,
                game.LocalAlive && acceptedOwn,
                game.Docked, acceptedOwn ? own.Loadout : null, game.Station.Profile,
                game.Station.Receipt, catalog);
            if (view == null || !view.Visible) return false;

            var heading = NativeMenuSkin.Heading;
            var subLabel = NativeMenuSkin.Note;
            var body = NativeMenuSkin.Skin.label;


            GUILayout.Space(8);
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            Label("Ship manifest · " + view.Hull, heading);
            GUILayout.Space(4);
            Label("Fitted equipment", subLabel);
            Label(view.Equipment, body);
            GUILayout.Space(4);
            Label("Cargo hold", subLabel);
            Label(view.Cargo, body);
            if (view.PlotWreckVisible)
            {
                GUILayout.Space(6);
                if (view.PlotWreckNeedsOwner != null)
                    Label("Plot Drift wreck · " + view.PlotWreckNeedsOwner, body);
                else
                {
                    bool CanPlot() => game.Station.Supported && !game.Station.PendingRequest
                        && !game.Station.PendingTrade && !game.Station.RecoveryRequired;
                    var profile = game.Station.Profile;
                    rowButton("manifest-plot", "Plot Drift wreck", CanPlot(), () =>
                    {
                        if (!CanPlot() || game.Station.Profile != profile) return;
                        // Same manual action as StationUIStorage. No retries.
                        game.Service(new JObject { ["t"] = "workshopItem", ["action"] = "plot", ["item"] = "wreckLead" },
                            Time.realtimeSinceStartupAsDouble);
                    });
                }
            }
            GUILayout.EndVertical();
            if (!view.ReceiptVisible)
            {
                GUILayout.Space(8);
                return true;
            }
            GUILayout.Space(8);
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            Label("Docking receipt", heading);
            GUILayout.Space(4);
            Label(view.ReceiptItems, body);
            Label(view.ReceiptXp, body);
            GUILayout.Space(6);
            // Deck buttons dispatch after drawing, not in the call to rowButton.
            // ConsumeReceipt rechecks the live receipt and only allows one dispatch.
            rowButton("manifest-receipt", view.ReceiptAction, presentation.ReceiptShortcutAvailable, () =>
            {
                var intent = presentation.ConsumeReceipt(game.PilotId, game.Generation,
                    game.Docked, game.Station.Profile, game.Station.Receipt, catalog);
                if (intent.Kind == FlightManifestPresentation.IntentKind.OpenStorage)
                    onReceipt?.Invoke(intent);
            });
            GUILayout.EndVertical();
            GUILayout.Space(8);
            return true;
        }
    }
}
