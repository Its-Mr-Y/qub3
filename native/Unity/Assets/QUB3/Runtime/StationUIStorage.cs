using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser workshop panes Storage (vault grid + paints and salvage) and Sell fish.
    public sealed partial class StationUI
    {
        bool sellFish;
        bool vaultGearRequested;
        string vaultSelected;
        FishBuyerPresentation fish;
        int fishRevision = -1;

        void VaultPage()
        {
            if (game.GearState == null && !vaultGearRequested)
            {
                vaultGearRequested = true;
                game.SendGear("snapshot");
            }
            fishBuyer.Bind(Catalog, profile, game.Station.Revision, game.Session,
                game.Generation, game.Docked, game.Session.Connected,
                game.Station.PendingRequest || game.Station.PendingTrade,
                game.Station.RecoveryRequired, game.Station.CorrelationAdmitted,
                game.Station.CommandError);
            if (sellFish)
            {
                finishInventory.Hide();
                SellFish();
                return;
            }
            Text("Your vault", h3);
            Text("Dock on the Hub ring to unload. Everything stored here is safe.", note);
            Gap(10);
            var stored = (profile["vault"] as JObject)?.Properties().Where(p => Number(p.Value) > 0).ToList()
                ?? new System.Collections.Generic.List<JProperty>();
            if (stored.Count == 0)
                Text("Empty. Mine in Haven or salvage pirate wrecks in the Drift, then bring it to the Hub station.", note);
            int columns = contentWidth >= 640 ? 4 : 2;
            float width = Column(contentWidth, columns, 10);
            for (int i = 0; i < stored.Count; i += columns)
            {
                RowStart();
                for (int c = 0; c < columns && i + c < stored.Count; c++)
                {
                    if (c > 0) Gap(10);
                    VaultCell(stored[i + c].Name, stored[i + c].Value.ToString(), width);
                }
                RowEnd();
                Gap(4);
            }
            if (vaultSelected != null && Vault(vaultSelected) > 0)
            {
                string flavor = NativeItemFlavor.Examine(vaultSelected, (string)Catalog["CRAFT"]?[vaultSelected]?["fam"]);
                if (flavor.Length > 0)
                    Text(Name(vaultSelected) + " · “" + flavor + "”", small);
            }
            Gap(14);
            Text("Stored weapons & modules (Gear Vault)", h3);
            Text("All unequipped base Hub/PvP weapons and looted gear modules are stored safely here.", note);
            Gap(6);
            var gearInv = game.GearState?["inventory"] as JArray;
            if (gearInv == null || gearInv.Count == 0)
            {
                Text("No unequipped weapons or modules currently in your Gear Vault.", small);
            }
            else
            {
                for (int i = 0; i < gearInv.Count; i++)
                {
                    if (!(gearInv[i] is JObject gItem)) continue;
                    string gId = (string)gItem["id"] ?? "";
                    string gName = (string)gItem["name"] ?? "Gear";
                    string gSlot = ((string)gItem["slot"] ?? "gear").ToUpperInvariant();
                    bool isStarter = gItem["starter"]?.Type == JTokenType.Boolean && (bool)gItem["starter"];
                    string gRar = isStarter ? "HUB / PVP BASE" : ((string)gItem["rarity"] ?? "common").ToUpperInvariant();
                    GUILayout.BeginHorizontal(rowA);
                    Text(gName + "  ·  " + gSlot + "  ·  " + gRar, bold);
                    GUILayout.FlexibleSpace();
                    if (!string.IsNullOrEmpty(gId) && Click("vault-equip:" + gId, "Equip", true, 96))
                        game.SendGear("equip", new JObject { ["itemId"] = gId });
                    GUILayout.EndHorizontal();
                    Gap(4);
                }
            }
            Gap(14);
            Text("Paints and salvage", h3);
            foreach (var entry in stored)
                SalvageRow(entry.Name, entry.Value.ToString());
            finishInventory.Draw(Catalog, profile, game.Station.Revision, Navigation, text, null);
        }

        void VaultCell(string key, string count, float width)
        {
            if (Button("vault:" + key, " ", cell, true, false, GUILayout.Width(width)))
                Defer(() => vaultSelected = key);
            if (Event.current.type != EventType.Repaint)
                return;
            var rect = GUILayoutUtility.GetLastRect();
            GUI.Label(new Rect(rect.x + 14, rect.y + 11, width - 28, 20), count, NativeFonts.ForText(bold, count));
            string label = Name(key);
            float icon = NativeFishIcons.Has(key) ? 26 : 0;
            if (icon > 0)
                NativeFishIcons.Draw(new Rect(rect.x + 10, rect.y + 33, 22, 22), key);
            GUI.Label(new Rect(rect.x + 14 + icon, rect.y + 35, width - 28 - icon, 26), label, NativeFonts.ForText(small, label));
        }

        // Browser #finish-inventory row: identify / unlock / plot the actionable items, or list them.
        void SalvageRow(string key, string count)
        {
            bool canister = Catalog["PAINT_CASES"][key] != null;
            bool finish = Catalog["FINISHES"][key] != null || key == "hunterGlow";
            bool lead = key == "wreckLead";
            if (!canister && !finish && !lead)
                return;
            GUILayout.BeginHorizontal(rowA);
            Text(Name(key) + "  ×" + count + (canister ? " · possible Mk I–V" : ""), bold);
            GUILayout.FlexibleSpace();
            if (canister && Click("identify" + key, "Identify", true, 110))
                Act("workshopItem", "action", "identify", "item", key);
            if (finish)
            {
                bool collected = Has(profile["finishes"], key);
                if (Click("unlock" + key, collected ? "Already collected" : "Unlock", !collected, 140))
                    Act("workshopItem", "action", "unlock", "item", key);
            }
            if (lead)
            {
                bool plotted = (bool?)profile["wreckTrip"] == true;
                if (Click("plot", plotted ? "Route plotted" : "Plot Drift wreck", !plotted, 140))
                    Act("workshopItem", "action", "plot", "item", key);
            }
            Gap(10);
            if (Button("list:" + key, "List for sale", btnText, true, false))
                Defer(() =>
                {
                    SetTab(4, false);
                    SetExchangeView("browse");
                    OpenOrderEditor("sell", key, null);
                });
            GUILayout.EndHorizontal();
            Gap(6);
        }

        bool Sell(string key, bool all) =>
            fishBuyer.TrySell(key, all, game.Session, game.Generation, game.Station.Revision,
                game.Docked, game.Session.Connected,
                game.Station.PendingRequest || game.Station.PendingTrade,
                game.Station.RecoveryRequired,
                request => game.Service(request, Time.realtimeSinceStartupAsDouble));

        void SellFish()
        {
            Text("Sell your catch", h3);
            Text(FishBuyerPresentation.Intro, note);
            if (fish == null || fishRevision != game.Station.Revision
                || !ReferenceEquals(fish.SessionIdentity, game.Session)
                || fish.Generation != game.Generation)
            {
                fishRevision = game.Station.Revision;
                try
                {
                    fish = FishBuyerPresentation.FromAccepted(Catalog, profile, game.Station.Revision,
                        game.Session, game.Generation);
                }
                catch (FormatException) { fish = null; }
            }
            if (fish == null)
            {
                Text("Fish buyer unavailable. Reconnect to refresh.", note);
                return;
            }
            Text(FishBuyerPresentation.Share + " · " + fish.Credits + " credits", note);
            if (fishBuyer.Issued && (!game.Station.CorrelationAdmitted || game.Station.RecoveryRequired))
                Text("Sale submitted. Reconnect before another sale.", small);
            Gap(8);
            if (fish.Rows.Count == 0)
            {
                Text(FishBuyerPresentation.Empty, note);
                return;
            }
            bool can = fishBuyer.CanSell;
            foreach (var row in fish.Rows)
            {
                GUILayout.BeginHorizontal(rowA);
                var iconRect = GUILayoutUtility.GetRect(22, 22, GUILayout.Width(22), GUILayout.Height(22));
                NativeFishIcons.Draw(iconRect, row.Key);
                Gap(6);
                Color rowColor = NativeUiTheme.RemapLegacy(row.Color, NativeUiTheme.Ink);
                Text("<color=" + H(rowColor) + ">" + row.Name + "</color>  <color="
                    + H(NativeUiTheme.InkDim) + ">×" + row.Count
                    + " · " + row.UnitPrice + " cr each · " + row.Rarity + "</color>", note);
                GUILayout.FlexibleSpace();
                if (Click("sell:" + row.Key, row.OneLabel, can, 80))
                    Sell(row.Key, false);
                Gap(6);
                if (Click("sellall:" + row.Key, row.AllLabel, can, 150))
                    Sell(row.Key, true);
                GUILayout.EndHorizontal();
                Gap(6);
            }
            GUILayout.BeginHorizontal(rowB);
            Text("Everything  " + fish.TotalText, bold);
            GUILayout.FlexibleSpace();
            if (Click("sellfish:all", "Sell all fish", can, 150))
                Sell("all", true);
            GUILayout.EndHorizontal();
        }
    }
}
