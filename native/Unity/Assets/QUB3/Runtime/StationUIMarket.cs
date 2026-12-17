using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    public sealed partial class StationUI
    {
        // A screen owns one detached quote. Station owns correlation, sequence and recovery;
        // do not reuse replies on entry, infer settlement from credits or retry a trade.
        sealed class MarketBoard
        {
            public Station Station;
            public int Generation, Revision;
            public JObject Offer, Receipt;
            public double RequestedAt, Expires, Unlock;
            public string Waiting, Notice;
            public bool Refresh = true, Review, Selling, Settling;
            public string Filter = "", Selected = "ferrite", Units = "1";
            public readonly List<JObject> Items = new List<JObject>();
            public int Page;
            public string Painted, Pressed;
        }

        MarketBoard market;
        const int MarketPageSize = 5;

        void LeaveMarket()
        {
            marketOpen = false;
            market = null;
            legacyFishReview = null;
        }

        void MarketFocus(string id)
        {
            focusedId = id;
            revealFocus = padFocus;
            scroll = Vector2.zero;
            clearTextFocus = true;
            activate = null;
        }

        bool CancelMarketReview()
        {
            if (legacyFishReview != null)
            {
                legacyFishReview = null;
                MarketFocus("wtab:sell");
                return true;
            }
            if (market?.Review != true || market.Waiting == "trade") return false;
            market.Review = false;
            market.Painted = market.Pressed = null;
            MarketFocus(market.Selling ? "market:sell" : "market:buy");
            return true;
        }

        bool MatchesMarketProfile(JObject offer) =>
            Number(offer["seq"]) == game.Station.TradeSequence
            && Number(offer["credits"]) == Number(profile["credits"])
            && ((JArray)offer["rows"]).All(r => Number(r["stock"]) == Vault((string)r["item"]))
            // Previously absent species have no quoted row; stale "all" must retire too.
            && (market.Selected != "all" || ((JArray)Catalog["FISH_KEYS"]).Sum(k => (decimal)Vault((string)k)) == Number(offer["fishCount"]));

        bool MarketReady(double now) =>
            market.Offer != null && market.Waiting == null && !market.Refresh
            && market.Station == game.Station && market.Generation == game.Generation
            && market.Revision == game.Station.MarketRevision && game.Station.MarketSupported
            && game.Docked && game.Playing && game.LocalAlive && game.Session?.Connected == true
            && game.Generation == game.Session.Generation && !game.Fatal
            && now < market.Expires && now >= market.Unlock && StationActionReady;

        // Advance only on Layout: a response must never change IMGUI's control tree mid-event.
        void SyncMarket(double now)
        {
            var station = game.Station;
            if (market == null || market.Station != station || market.Generation != game.Generation)
            {
                market = new MarketBoard { Station = station, Generation = game.Generation };
                legacyFishReview = null;
            }
            var m = market;
            if (station.RecoveryRequired)
            {
                m.Review = m.Refresh = false;
                m.Waiting = null;
                m.Offer = null;
                return; // the station recovery warning takes precedence over old terms
            }
            if (!StationActionReady) return;
            if (m.Waiting != null)
            {
                var reply = station.MarketRevision != m.Revision ? station.MarketReply : null;
                m.Revision = station.MarketRevision;
                bool ok = (string)reply?["op"] == m.Waiting && (bool?)reply?["ok"] == true;
                if (m.Waiting == "trade")
                {
                    m.Receipt = ok ? (JObject)reply["receipt"] : null;
                    m.Notice = ok ? null : (string)reply?["msg"] ?? "Check your vault and last receipt before trying again.";
                    m.Review = false;
                    m.Refresh = true;
                    m.Units = "1";
                    m.Offer = null;
                    MarketFocus(m.Selling ? "market:sell" : "market:buy");
                }
                else if (ok)
                {
                    m.Receipt = reply["last"] as JObject ?? m.Receipt;
                    m.Offer = (JObject)reply["offer"];
                    // Charge the network round trip against the TTL, never against the pilot.
                    m.Expires = m.RequestedAt + Number(m.Offer["ttlMs"]) / 1000d;
                    if (now >= m.Expires || !MatchesMarketProfile(m.Offer))
                    {
                        m.Offer = null;
                        m.Notice = "Vault or terms changed. Refresh for a new quote.";
                    }
                    else
                        MarketItems();
                }
                else
                {
                    m.Offer = null;
                    m.Notice = (string)reply?["msg"] ?? "No quote received. Refresh to try again.";
                }
                m.Waiting = null;
            }
            if (m.Offer != null && (now >= m.Expires || station.MarketRevision != m.Revision || !MatchesMarketProfile(m.Offer)))
            {
                if (CancelMarketReview()) m.Notice = "Review cancelled. Check the new quote before trading.";
                m.Refresh = true;
            }
            if (!m.Refresh) return;
            m.Refresh = false;
            m.Painted = m.Pressed = null;
            m.RequestedAt = now;
            if (Act("dockQuote"))
            {
                m.Waiting = "quote";
                m.Revision = station.MarketRevision;
            }
            else
            {
                m.Offer = null;
                m.Notice = "Dock at the Hub and refresh to request prices.";
            }
        }

        // Preserve item identity across a refresh, never an index or a vanished species.
        void MarketItems()
        {
            var m = market;
            m.Items.Clear();
            m.Items.AddRange(((JArray)m.Offer["rows"]).OfType<JObject>()
                .Where(r => (m.Selling ? Number(r["stock"]) > 0 : Number(r["ask"]) > 0)
                    && (m.Filter == "" || (string)r["kind"] == m.Filter))
                .OrderBy(r => (string)r["kind"] == "fish" ? 0 : 1));
            int index = m.Items.FindIndex(r => (string)r["item"] == m.Selected);
            if (index < 0 && !(m.Selected == "all" && m.Selling && Number(m.Offer["fishCount"]) > 0))
            {
                m.Selected = (string)m.Items.FirstOrDefault()?["item"];
                m.Units = "1";
            }
            m.Page = Math.Max(0, index) / MarketPageSize;
        }

        void MarketBrowse(bool selling, string filter, string id)
        {
            market.Selling = selling;
            market.Filter = filter;
            market.Selected = selling ? null : "ferrite";
            market.Units = "1";
            MarketItems();
            MarketFocus(id);
        }

        void MarketPick(string key)
        {
            market.Selected = key;
            market.Units = "1";
            // On a stacked board the ticket lives above the results. Return to its safe mode switch.
            MarketFocus(contentWidth < 748 ? (market.Selling ? "market:sell" : "market:buy")
                : key == "all" ? "market:allfish" : "market:item:" + key);
        }

        // A click means the exact detached terms painted, not the item now under the pointer.
        // In particular, mouse-down cannot straddle a refresh or a change of quantity.
        void MarketTrade(string caption, bool valid, bool needsReview, long n, float width)
        {
            var m = market;
            string id = m.Review ? "market:confirm" : "market:trade";
            string side = m.Selling ? "sell" : "buy";
            string quote = (string)m.Offer["id"];
            string ticket = id + ":" + quote + ":" + side + ":" + m.Selected + ":" + n;
            double now = Time.realtimeSinceStartupAsDouble;
            bool ready = valid && MarketReady(now);
            var before = Event.current.type;
            bool clicked = Button(id, caption, needsReview && !m.Review ? btnGold : btnPri,
                ready, true, GUILayout.Width(width));
            if (before == EventType.Repaint) m.Painted = ready ? ticket : null;
            if (before == EventType.MouseDown && Event.current.type == EventType.Used)
                m.Pressed = ready ? ticket : null;
            if (!clicked || !ready || m.Painted != ticket || (before != EventType.Layout && m.Pressed != ticket))
                return;
            m.Painted = m.Pressed = null;
            if (needsReview && !m.Review)
            {
                Defer(() =>
                {
                    m.Review = true;
                    m.Unlock = Time.realtimeSinceStartupAsDouble + .45;
                    MarketFocus("market:back");
                });
                return;
            }
            m.Unlock = now + .45;
            if (Act("dockTrade", "quote", quote, "side", side, "item", m.Selected, "n", n))
            {
                m.Waiting = "trade";
                m.Revision = game.Station.MarketRevision;
            }
            else
                Defer(() =>
                {
                    CancelMarketReview();
                    m.Notice = "Not submitted. Check the refreshed terms.";
                    m.Refresh = true;
                });
        }

        void CompareMarket()
        {
            string key = market.Selected;
            string view = market.Selling ? "sell" : "browse";
            SetTab(4, false);
            if (!string.IsNullOrEmpty(key) && key != "all")
            {
                bookItem = key;
                moreFilters = true;
            }
            SetExchangeView(view);
        }

        void HubMarket()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (Event.current.type == EventType.Layout)
            {
                SyncMarket(now);
                market.Settling = market.Waiting == "trade";
            }
            var m = market;
            if (m == null || game.Station.RecoveryRequired) return;
            bool wide = contentWidth >= 748;
            bool busy = m.Waiting != null || !StationActionReady;
            string clock = m.Waiting == "trade" ? "Settling…" : busy ? "Updating…"
                : m.Offer == null ? "No quote" : "Quote · " + Math.Max(0, Math.Ceiling(m.Expires - now)) + "s";
            RowStart();
            DockbotPortrait();
            Gap(10);
            GUILayout.BeginVertical();
            Text("Hub Market  /  Dockbot", h3);
            Text(m.Selling ? "“I pay now. Other pilots might pay more.”" : "“I have what you need. You pay for convenience.”", text);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            if (contentWidth < 490) { RowEnd(); RowStart(); }
            Text(clock, bold, GUILayout.Width(104));
            if (!m.Review && Button("market:refresh", "Refresh", seg, !busy, true, GUILayout.Width(82)))
                Defer(() => { m.Refresh = true; m.Notice = null; });
            RowEnd();
            if (!string.IsNullOrEmpty(m.Notice)) Text(m.Notice, bold);
            if (m.Settling) Text("Submitted to Dockbot. Waiting for your receipt…", bold);
            if (!m.Review && m.Receipt != null) MarketReceipt(m.Receipt);
            if (m.Offer == null) return;
            Gap(6);
            if (m.Review)
            {
                MarketTicket(contentWidth);
                return;
            }
            float listWidth = wide ? (float)Math.Floor((contentWidth - 14) * .47f) : contentWidth;
            float ticketWidth = wide ? contentWidth - listWidth - 14 : contentWidth;
            if (wide) RowStart();
            GUILayout.BeginVertical(GUILayout.Width(listWidth));
            RowStart();
            float half = Column(listWidth, 2, 6);
            if (Button("market:buy", "Buy from Dockbot", m.Selling ? btn : segOn, !busy, false, GUILayout.Width(half), GUILayout.Height(40)))
                Defer(() => MarketBrowse(false, "", "market:buy"));
            Gap(6);
            if (Button("market:sell", "Sell to Dockbot", m.Selling ? segOn : btn, !busy, false, GUILayout.Width(half), GUILayout.Height(40)))
                Defer(() => MarketBrowse(true, "", "market:sell"));
            RowEnd();
            if (!wide) MarketTicket(ticketWidth);
            MarketList(listWidth);
            GUILayout.EndVertical();
            if (wide)
            {
                Gap(14);
                MarketTicket(ticketWidth);
                RowEnd();
            }
            Text("Arrows / D-pad move · Enter / A select · Esc / B back   |   Exchange [5] for player orders", small);
        }

        void MarketReceipt(JObject receipt)
        {
            bool buy = (string)receipt["side"] == "buy";
            long unit = Number(receipt["unit"]);
            GUILayout.BeginHorizontal(stnote);
            GUILayout.BeginVertical();
            Text("Last receipt #" + receipt["seq"] + "   ·   " + (buy ? "Bought " : "Sold ")
                + receipt["n"] + " × " + receipt["name"] + (unit > 0 ? " at " + unit + " cr" : "")
                + "   ·   " + (buy ? "−" : "+") + Number(receipt["total"]).ToString("N0") + " cr", bold);
            Text("After trade: " + Number(receipt["stock"]).ToString("N0") + " in vault   ·   "
                + Number(receipt["credits"]).ToString("N0") + " cr", text);
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            if (Button("market:vault", "View vault", seg, true, false, GUILayout.Width(96)))
                Defer(() =>
                {
                    vaultSelected = (string)receipt["item"] == "all" ? null : (string)receipt["item"];
                    SetTab(3);
                });
            RowEnd();
        }

        void MarketFilter(string filterKey, string caption, float width)
        {
            string id = "market:" + (filterKey == "" ? "all" : filterKey);
            if (Button(id, caption, market.Filter == filterKey ? segOn : seg, true, false, GUILayout.Width(width)))
                Defer(() => MarketBrowse(market.Selling, filterKey, id));
        }

        void MarketList(float width)
        {
            var m = market;
            float cellWidth = Column(width, m.Selling ? 4 : 3, 4);
            RowStart();
            MarketFilter("", m.Selling ? "Owned" : "All", cellWidth);
            Gap(4);
            MarketFilter("ore", "Ore", cellWidth);
            Gap(4);
            MarketFilter("salvage", "Salvage", cellWidth);
            if (m.Selling)
            {
                Gap(4);
                MarketFilter("fish", "Fish", cellWidth);
            }
            RowEnd();
            if (m.Selling && (m.Filter == "" || m.Filter == "fish") && Number(m.Offer["fishCount"]) > 0)
            {
                string label = "All fish only   ·   " + m.Offer["fishCount"] + " for " + Number(m.Offer["fishTotal"]).ToString("N0") + " cr";
                if (Button("market:allfish", label, m.Selected == "all" ? segOn : btnGold, true, false, GUILayout.Width(width)))
                    Defer(() => MarketPick("all"));
            }
            if (m.Items.Count == 0)
            {
                Text(m.Filter == "fish" ? FishBuyerPresentation.Empty : "No eligible stock in your vault. Try another filter or buy supplies.", text);
                return;
            }
            int start = m.Page * MarketPageSize;
            for (int i = start; i < Math.Min(m.Items.Count, start + MarketPageSize); i++)
            {
                var r = m.Items[i];
                string key = (string)r["item"];
                if (Button("market:item:" + key, "", key == m.Selected ? segOn : option, true, false,
                    GUILayout.Width(width), GUILayout.Height(48)))
                    Defer(() => MarketPick(key));
                if (Event.current.type != EventType.Repaint) continue;
                var rect = GUILayoutUtility.GetLastRect();
                NativeItemIcons.Draw(new Rect(rect.x + 8, rect.y + 6, 36, 36), key);
                string name = (string)r["name"];
                string category = (string)r["kind"] == "fish" ? (string)Catalog["FISH"]?[key]?["r"] ?? "fish" : (string)r["kind"];
                string stock = "Vault: " + Number(r["stock"]).ToString("N0") + "   ·   " + category;
                GUI.Label(new Rect(rect.x + 52, rect.y + 5, width - 148, 21), name, NativeFonts.ForText(bold, name));
                GUI.Label(new Rect(rect.x + 52, rect.y + 25, width - 68, 19), stock, small);
                GUI.Label(new Rect(rect.xMax - 103, rect.y + 5, 92, 38),
                    r[m.Selling ? "bid" : "ask"] + " cr each", money);
            }
            if (m.Items.Count <= MarketPageSize) return;
            RowStart();
            if (Button("market:prev", "‹ Previous", seg, start > 0, false))
                Defer(() => m.Page--);
            GUILayout.FlexibleSpace();
            Text((m.Page + 1) + " / " + ((m.Items.Count - 1) / MarketPageSize + 1), bold);
            GUILayout.FlexibleSpace();
            if (Button("market:next", "Next ›", seg, start + MarketPageSize < m.Items.Count, false))
                Defer(() => m.Page++);
            RowEnd();
        }

        void MarketStep(string id, string caption, long value, long max, float width)
        {
            string next = Math.Max(1, Math.Min(max, value)).ToString(CultureInfo.InvariantCulture);
            if (Button("market:" + id, caption, seg, max > 0 && next != market.Units, false, GUILayout.Width(width)))
                Defer(() => market.Units = next);
        }

        void MarketQuantity(float width, long n, long max)
        {
            RowStart();
            float w = Column(width - 72, 5, 4);
            MarketStep("minusTen", "−10", n - 10, max, w);
            Gap(4);
            MarketStep("minus", "−1", n - 1, max, w);
            Gap(4);
            GUI.SetNextControlName("stationText:market");
            string input = GUILayout.TextField(market.Units, 5, field, GUILayout.Width(64), GUILayout.Height(32));
            if (input != market.Units)
            {
                market.Painted = market.Pressed = null;
                Defer(() => market.Units = input);
            }
            Gap(4);
            MarketStep("plus", "+1", n + 1, max, w);
            Gap(4);
            MarketStep("ten", "+10", n + 10, max, w);
            Gap(4);
            MarketStep("max", "Max", max, max, w);
            RowEnd();
        }

        void MarketTicket(float width)
        {
            var m = market;
            bool all = m.Selected == "all";
            var row = m.Items.FirstOrDefault(r => (string)r["item"] == m.Selected);
            if (row == null && !all) return;
            bool sell = m.Selling;
            string action = sell ? "Sell" : "Buy";
            long unit = all ? 0 : Number(row[sell ? "bid" : "ask"]);
            long stock = all ? Number(m.Offer["fishCount"]) : Number(row["stock"]);
            long max = all ? stock : Number(row[sell ? "maxSell" : "maxBuy"]);
            long balance = Number(m.Offer["credits"]);
            long n = all ? stock : Units(m.Units, out int parsed) ? parsed : 0;
            bool valid = n > 0 && n <= max && (!all || (bool)m.Offer["canSellAll"]);
            long total = all ? Number(m.Offer["fishTotal"]) : valid ? unit * n : 0;
            bool needsReview = sell ? all || n > 1 : total >= 100 || total * 4 >= balance;
            string name = all ? "All fish" : (string)row["name"];
            float inner = width - 20;
            GUILayout.BeginVertical(board, GUILayout.Width(width));
            if (m.Review) Text(sell ? "Review sale to Dockbot" : "Review purchase from Dockbot", h3);
            RowStart();
            if (!all)
            {
                OrderIcon(m.Selected);
                Gap(10);
            }
            GUILayout.BeginVertical();
            Text(name + (all ? " only" : "   ·   " + unit + " cr each"), itemName);
            Text(all ? "All species in your vault. No other items will be sold." : (string)row["use"], text);
            GUILayout.EndVertical();
            RowEnd();
            Gap(4);
            Text(all ? "Your collection keeps every catch. Fixed payout by species." : (string)row["reason"], bold);
            if (!all && (string)row["kind"] != "fish")
                Text(sell ? "Dockbot resells for " + row["ask"] + " cr each." : "Dockbot buys back at " + row["bid"] + " cr each.", text);
            if (all)
                Text(string.Join("  ·  ", m.Items.Where(r => (string)r["kind"] == "fish")
                    .Select(r => r["stock"] + " × " + r["name"] + " @ " + r["bid"] + " cr")), text);
            else if (!m.Review)
            {
                Text("Quantity   ·   " + max.ToString("N0") + (sell ? " sellable now" : " available within budget"), text);
                MarketQuantity(inner, n, max);
            }
            Gap(5);
            Divider(NativeUiTheme.Border);
            Gap(4);
            if (valid)
            {
                Text((all ? "Sell " + n + " fish" : n + " × " + unit + " cr") + "   ·   "
                    + (sell ? "Receive " : "Pay ") + total.ToString("N0") + " cr", h3);
                Text("Vault: " + stock.ToString("N0") + " → " + (sell ? stock - n : stock + n).ToString("N0")
                    + "   ·   Balance: " + balance.ToString("N0") + " → " + (sell ? balance + total : balance - total).ToString("N0") + " cr", bold);
            }
            else
            {
                Text("Vault: " + stock.ToString("N0") + "   ·   Balance: " + balance.ToString("N0") + " cr", bold);
                Text(all ? "Over the limit. Sell one species at a time."
                    : !sell && unit > balance ? "Short by " + (unit - balance) + " cr. Compare player prices or sell stock."
                    : max == 0 ? "No trade available within the current limits."
                    : "Enter a whole quantity from 1 to " + max + ".", text);
            }
            Gap(6);
            string caption = !valid ? "Unavailable" : (m.Review ? "Confirm " : needsReview ? "Review · " : "")
                + action + " " + n + (all ? " fish" : " × " + name) + "   ·   " + total.ToString("N0") + " cr";
            if (m.Review && !m.Settling)
            {
                if (Button("market:back", "Cancel · Esc / B", btn, true, false, GUILayout.Width(inner)))
                    Defer(() => CancelMarketReview());
            }
            MarketTrade(caption, valid, needsReview, n, inner);
            if (!m.Review && Button("market:exchange", "Compare with pilots on the Exchange →", btnText, true, false, GUILayout.Width(inner)))
                Defer(CompareMarket);
            GUILayout.EndVertical();
        }

        // NativeHubDockMechanic's titanium head, crown trim, amber mast and twin cyan optics.
        // A station-scale portrait, using the existing theme primitives rather than a second actor.
        void DockbotPortrait()
        {
            var r = GUILayoutUtility.GetRect(50, 48, GUILayout.Width(50), GUILayout.Height(48));
            if (Event.current.type != EventType.Repaint) return;
            void Part(int x, int y, int w, int h, Color color) => Fill(new Rect(r.x + x, r.y + y, w, h), color, 1);
            var gold = NativeUiTheme.Gold;
            var metal = Mix(NativeUiTheme.InkDim, NativeUiTheme.Surface, .35f);
            var glow = NativeUiTheme.Secondary;
            Fill(r, NativeUiTheme.InputBg, 5);
            Part(10, 6, 2, 10, metal);
            Part(9, 4, 4, 4, gold);
            Part(14, 11, 22, 4, gold);
            Part(4, 19, 42, 9, gold);
            Part(7, 14, 36, 18, metal);
            Part(10, 17, 30, 12, NativeUiTheme.Backdrop);
            Part(14, 20, 7, 5, glow);
            Part(29, 20, 7, 5, glow);
            Part(23, 27, 4, 1, gold);
            Part(9, 34, 32, 10, gold);
            Part(13, 34, 24, 10, metal);
            Part(19, 37, 12, 3, glow);
        }
    }
}
