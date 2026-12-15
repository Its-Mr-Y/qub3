using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Host calls Draw only when its main menu owns input. Nothing here opens a station,
    // sends a service request, changes player facts, or replaces station/source transport.
    public sealed class NativeFlightManifest
    {
        readonly FlightManifestPresentation presentation = new FlightManifestPresentation();
        public void Clear() => presentation.Clear();

        static void Label(string text, GUIStyle style) =>
            GUILayout.Label(text, NativeFonts.ForText(style, text));

        public void Draw(Game game, JObject catalog, Action<FlightManifestPresentation.Intent> onReceipt,
            Func<string, string, bool, bool> rowButton = null)
        {
            if (game == null) { Clear(); return; }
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
            if (view == null || !view.Visible) return;

            var heading = NativeMenuSkin.Heading;
            var subLabel = NativeMenuSkin.Note;
            var body = NativeMenuSkin.Skin.label;
            var button = NativeMenuSkin.Button(false);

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
                    bool canPlot = game.Station.Supported
                        && !game.Station.PendingRequest
                        && !game.Station.PendingTrade
                        && !game.Station.RecoveryRequired;
                    const string plotText = "Plot Drift wreck";
                    bool plotClicked;
                    if (rowButton != null)
                        plotClicked = rowButton("manifest-plot", plotText, canPlot);
                    else
                    {
                        bool prior = GUI.enabled;
                        GUI.enabled = prior && canPlot;
                        plotClicked = GUILayout.Button(plotText, NativeFonts.ForText(button, plotText));
                        GUI.enabled = prior;
                    }
                    // Same request as StationUIStorage's Plot button; the server still validates it.
                    if (plotClicked && canPlot)
                        game.Service(new JObject { ["t"] = "workshopItem", ["action"] = "plot", ["item"] = "wreckLead" },
                            Time.realtimeSinceStartupAsDouble);
                }
            }
            GUILayout.EndVertical();
            if (!view.ReceiptVisible)
            {
                GUILayout.Space(8);
                return;
            }
            GUILayout.Space(8);
            GUILayout.BeginVertical(NativeMenuSkin.Card);
            Label("Docking receipt", heading);
            GUILayout.Space(4);
            Label(view.ReceiptItems, body);
            Label(view.ReceiptXp, body);
            GUILayout.Space(6);
            bool canReceipt = presentation.ReceiptShortcutAvailable;
            bool clicked;
            if (rowButton != null)
                clicked = rowButton("manifest-receipt", view.ReceiptAction, canReceipt);
            else
            {
                bool enabled = GUI.enabled;
                GUI.enabled = enabled && canReceipt;
                clicked = GUILayout.Button(view.ReceiptAction, NativeFonts.ForText(button, view.ReceiptAction));
                GUI.enabled = enabled;
            }
            if (clicked && canReceipt)
            {
                var intent = presentation.ConsumeReceipt(game.PilotId, game.Generation,
                    game.Docked, game.Station.Profile, game.Station.Receipt, catalog);
                if (intent.Kind == FlightManifestPresentation.IntentKind.OpenStorage)
                    onReceipt?.Invoke(intent);
            }
            GUILayout.EndVertical();
            GUILayout.Space(8);
        }
    }
}
