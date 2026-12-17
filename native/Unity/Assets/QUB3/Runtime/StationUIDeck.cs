using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser #menu while docked: the Workshop/Hangar/Skills strip, then journey cards and pilot activity.
    public sealed partial class StationUI
    {
        bool projectsOpen;

        void Deck()
        {
            string hullKey = (string)profile["lo"]?["hull"];
            string hullName = (!string.IsNullOrEmpty(hullKey) ? (string)Catalog["HULLS"]?[hullKey]?["name"] : null)
                ?? Name(hullKey ?? "");
            string activeBuff = (string)(game.BioState?["buff"] as JObject)?["name"];
            string statusLine = "Pilot " + game.Callsign + " · " + hullName + " · Hull " + game.Hp
                + " / Shield " + game.Shield + " · " + Number(profile["credits"]).ToString("N0") + " cr";
            if (!string.IsNullOrEmpty(activeBuff))
                statusLine += " · Active Ration: " + activeBuff;
            Text(statusLine, small);
            Gap(8);

            // Live crop readiness count for Bio-Lab tile
            int readyPlots = NativeMmoPanel.CountReadyBioPlots(game);
            int topRating = (int)Math.Max(Number(profile["rating"]), Number(profile["solo"]?["rating"]));
            NativeMmoPanel.ResolveRankTier(topRating, out string tierName, out _, out _, out _);

            float third = Column(contentWidth, 3, 0);
            RowStart();
            MenuEntry("tab2", "Workshop [2]", "Craft, equip & Hub Market", 2, third);
            MenuEntry("tab1", "Hangar [3]", "Ship, guns & paint", 1, third);
            MenuEntry("tab4", "Exchange [5]", "Player market & Bio goods", 4, third);
            RowEnd();
            Gap(6);
            RowStart();
            MenuActionEntry("tabbio", "Bio-Lab [J]",
                readyPlots > 0 ? readyPlots + " crops ready · Cook & Skim" : "Hydroponics, Cooking & Skim",
                () => app.ToggleBioLabFromDock(), third, false);
            MenuActionEntry("tabpvp", "PvP Hub [V]",
                tierName + " (" + topRating + ") · 1v1, 5v5, Duels",
                () => app.ToggleRankedPvpFromDock(), third, true);
            MenuEntry("tab5", "Skills [6]", "10 Career Skills & XP", 5, third);
            RowEnd();
            Gap(10);
            RowStart();
            if (Button("pilotcmd", "Gear, Stats & Guild [G]", btn, true, false))
                Defer(() => app.TogglePilotFromDock());
            Gap(8);
            if (Button("dockguide", "Station & Tab Guide", btn, true, false))
                Defer(() => app.OpenDockGuide());
            Gap(8);
            if (Button("pilotguide", "Pilot Guide (5-Step Briefing)", btn, true, false))
                Defer(() => app.OpenPilotGuide());
            GUILayout.FlexibleSpace();
            RowEnd();
            Divider(NativeUiTheme.Border);
            Gap(20);
            bool wide = contentWidth >= 700;
            float left = wide ? Mathf.Floor((contentWidth - 26) * 1.1f / 2.1f) : contentWidth;
            float rightWidth = wide ? contentWidth - 26 - left : contentWidth;
            if (wide) RowStart();
            GUILayout.BeginVertical(GUILayout.Width(left));
            RimLossCard();
            PinnedOrderCard();
            ReceiptCard();
            CargoCard();
            ProjectsCard(left);
            GUILayout.EndVertical();
            if (wide) Gap(26);
            GUILayout.BeginVertical(GUILayout.Width(rightWidth));
            PilotCards();
            GUILayout.EndVertical();
            if (wide) RowEnd();
        }

        GUIStyle deckNavStyle;

        void MenuEntry(string id, string caption, string detailText, int page, float width)
        {
            MenuActionEntry(id, caption, detailText, () => SetTab(page), width, page != 2);
        }

        void MenuActionEntry(string id, string caption, string detailText, Action action, float width, bool leftDivider)
        {
            deckNavStyle ??= new GUIStyle(tabStyle) { fixedHeight = 0 };
            if (Button(id, " ", deckNavStyle, true, false, GUILayout.Width(width), GUILayout.Height(66)))
                Defer(action);
            if (Event.current.type != EventType.Repaint)
                return;
            var rect = GUILayoutUtility.GetLastRect();
            bool hover = rect.Contains(Event.current.mousePosition);
            if (hover)
                Fill(new Rect(rect.x, rect.yMax - 2, rect.width, 2), NativeUiTheme.Accent);
            if (leftDivider)
                Fill(new Rect(rect.x, rect.y + 6, 1, rect.height - 12), NativeUiTheme.Border);
            GUI.Label(new Rect(rect.x + 14, rect.y + 12, rect.width - 18, 22), caption, NativeFonts.ForText(itemName, caption));
            GUI.Label(new Rect(rect.x + 14, rect.y + 38, rect.width - 18, 18), detailText, NativeFonts.ForText(small, detailText));
        }

        static string Items(JToken items) =>
            items is JObject o && o.Properties().Any()
                ? string.Join(", ", o.Properties().Select(p => p.Value + " × " + Name(p.Name)))
                : "None";

        void RimLossCard()
        {
            if (!(profile["lastRimLoss"] is JObject loss))
                return;
            GUILayout.BeginVertical(journey);
            Text("Last Black Rim loss", h3);
            Text("Dropped in wreck", bold);
            Text(Items(loss["dropped"]), text);
            Text("Returned with ship", bold);
            Text(Items(loss["kept"]), text);
            GUILayout.EndVertical();
            Gap(14);
        }

        void PinnedOrderCard()
        {
            if (!orderGoal.Active)
                return;
            GUILayout.BeginVertical(journey);
            Text("Pinned buy order", h3);
            Text(PinnedGoalText(true, profile), text);
            RowStart();
            if (Button("reviewgoal", "Review order at Exchange", btn, true, false))
                Defer(OpenPinnedExchange);
            Gap(10);
            if (Button("cleargoal", "Unpin", btnText, true, false))
                Defer(UnpinGoal);
            GUILayout.FlexibleSpace();
            RowEnd();
            GUILayout.EndVertical();
            Gap(14);
        }

        void ReceiptCard()
        {
            var receipt = game.Station.Receipt;
            if (receipt == null)
                return;
            GUILayout.BeginVertical(journey);
            Text("Docking receipt", h3);
            Text("Moved to your vault · " + Items(receipt["items"]), text);
            Text("+" + Number(receipt["xp"]).ToString("N0") + " Hauling XP", bold);
            string canister = (receipt["items"] as JObject)?.Properties()
                .Where(e => Number(e.Value) > 0)
                .Select(e => e.Name).FirstOrDefault(k => Catalog["PAINT_CASES"]?[k] != null);
            RowStart();
            if (canister != null && Vault(canister) > 0)
            {
                string canisterKind = (string)Catalog["PAINT_CASES"]?[canister]?[0] ?? Name(canister);
                if (Click("receiptidentify", "Identify " + canisterKind + " canister", true, 280))
                    Act("workshopItem", "action", "identify", "item", canister);
                Gap(8);
            }
            if (Button("receiptstorage", "View storage", btn, true, false))
                Defer(() => SetTab(3));
            GUILayout.FlexibleSpace();
            RowEnd();
            GUILayout.EndVertical();
            Gap(14);
        }

        void CargoCard()
        {
            GUILayout.BeginVertical(box);
            Text("Cargo hold · " + Number(profile["used"]) + " / " + Number(profile["cap"]) + " units", bold);
            var cargo = (profile["cargo"] as JObject)?.Properties().Where(p => Number(p.Value) > 0).ToList();
            if (cargo != null)
                foreach (var entry in cargo)
                    Text(entry.Value + " × " + Name(entry.Name), text);
            Text(app.CockpitKey("gear") + " retracts gear and lifts off (close services first).", small);
            GUILayout.EndVertical();
            Gap(14);
        }

        // Browser "Your first ship license" disclosure on the menu.
        void ProjectsCard(float width)
        {
            GUILayout.BeginVertical(box);
            if (Button("projects", (projectsOpen ? "− " : "+ ") + "Your first ship license · Choose a project", btnText, true, false))
                Defer(() => projectsOpen = !projectsOpen);
            if (projectsOpen)
            {
                Text("Finish any one project to choose an Interceptor or Frigate permanently. Try both in the Hangar first. One license per pilot.", small);
                // A candidate project/license intent never mutates local progress or ownership.
                NativeProjectLicenses.Draw(NativeProjectLicenses.Snapshot(Catalog, profile),
                    Label, (id, caption, allowed) => Click(id, caption, allowed),
                    candidate => Send(candidate));
            }
            GUILayout.EndVertical();
            Gap(14);
        }

        // Single source of truth for the Flight Deck 'Latest update' panel (MenuParity.Changelog).
        static string[][] LatestUpdate => MenuParity.Changelog;

        GUIStyle listName, listText;

        void PilotCards()
        {
            listName ??= TextStyle(13, H(NativeUiTheme.Ink), NativeFonts.Face.ChakraSemiBold);
            listText ??= TextStyle(12, H(Mix(NativeUiTheme.InkDim, NativeUiTheme.Ink, 0.53f)), NativeFonts.Face.ChakraRegular);
            GUILayout.BeginVertical(box);
            Text(MenuParity.ChangelogDate, eyebrow);
            Text("Latest update", h3);
            Text("Dispatches from the Hub.", small);
            Gap(6);
            foreach (var item in LatestUpdate)
            {
                Text(item[0], listName);
                Text(item[1], listText);
                Gap(4);
            }
            Text("Your progress is preserved. Use Feedback to report bugs, confusing instructions or performance issues.", small);
            GUILayout.EndVertical();
            Gap(14);
            GUILayout.BeginVertical(box);
            Text("Arena", h3);
            Text(profile["rating"] + " rating · " + profile["w"] + "W " + profile["l"] + "L " + profile["d"] + "D · "
                + profile["kills"] + " kills / " + profile["deaths"] + " deaths", text);
            Gap(8);
            Text("Ranked 1v1", h3);
            Text(profile["solo"]?["rating"] + " rating · " + profile["solo"]?["matches"] + " matches", text);
            GUILayout.EndVertical();
            Gap(14);
            GUILayout.BeginVertical(box);
            Text("Unlocked cosmetics", h3);
            var cosmetics = profile["cosmetics"] as JArray;
            var visibleCosmetics = cosmetics?.Where(c => !IsRemovedGardenSkin(c?.ToString())).ToList();
            Text(visibleCosmetics == null || visibleCosmetics.Count == 0 ? "None yet."
                : string.Join(", ", visibleCosmetics.Select(c => Name(c.ToString()))), text);
            GUILayout.EndVertical();
        }

        static bool IsRemovedGardenSkin(string id)
        {
            switch (id)
            {
                case "frog":
                case "bee":
                case "strawberry":
                case "carrot":
                case "eggplant":
                case "pea-pod":
                    return true;
                default:
                    return false;
            }
        }
    }
}
