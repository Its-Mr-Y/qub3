using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Detached, server-owned display data. No speculative inventory/credits or transaction replay.
    public sealed class Station
    {
        static readonly HashSet<string> Operations = new HashSet<string>(StringComparer.Ordinal)
        {
            "starter",
            "buy",
            "upgrade",
            "lo",
            "mount",
            "craft",
            "fit",
            "sell",
            "dockQuote",
            "dockTrade",
            "refine",
            "postBook",
            "postOrder",
            "workshopItem",
            "equipLivery",
            "setPilot",
            "equipDashboard",
            "project",
            "license",
        };
        JObject profile,
            book,
            receipt,
            guideProfile;
        // Exact full pubProf guide fields plus accepted cg deltas; unlike Profile's backwards-compatible merge,
        // an absent field on a fresh full profile cannot inherit stale first-outing progress.
        public JObject GuideProfile => guideProfile == null ? null : (JObject)guideProfile.DeepClone();
        public JObject Profile => profile == null ? null : (JObject)profile.DeepClone();
        public JObject Book => book == null ? null : (JObject)book.DeepClone();
        public JObject Receipt => receipt == null ? null : (JObject)receipt.DeepClone();
        public JArray Liveries { get; private set; }
        public JArray AccountLiveries { get; private set; }
        public string EquippedLivery { get; private set; }
        public string Note { get; private set; } = "";
        public bool Supported { get; private set; }
        public bool PilotSupported { get; private set; }
        public bool PilotConfirmed => PilotSupported && PilotStyle.Confirmed(guideProfile);
        public string PilotLook => PilotSupported ? PilotStyle.Look(guideProfile) : PilotStyle.DefaultLook;
        public string Dashboard(string hull) => PilotSupported ? PilotStyle.Equipped(guideProfile, hull) : PilotStyle.None;
        public bool MarketSupported { get; private set; }
        public JObject MarketReply => (JObject)marketReply?.DeepClone();
        public int MarketRevision { get; private set; }
        JObject marketReply;
        double quoteSentAt;
        MarketCommand pendingMarket;
        public bool PendingTrade { get; private set; }
        public bool PendingRequest { get; private set; }
        // Unsequenced mutating service replies carry no request ID. Only an accepted
        // new-session welcome can reopen the lane; no profile/cargo/note is an ACK.
        public bool RecoveryRequired { get; private set; }
        bool awaitingFreshWelcome;
        string pendingOperation;
        // station-correlation: per-session ids; only the pending id's cdone resolves a command.
        public bool CorrelationAdmitted { get; private set; }
        public string PendingCid { get; private set; }
        public bool CommandError { get; private set; }
        string cidPrefix = "";
        int cidCounter;
        public long TradeSequence { get; private set; } = -1;
        public int Revision { get; private set; }
        long expectedTrade;
        double sentAt;

        public void Reset()
        {
            awaitingFreshWelcome |= RecoveryRequired || PendingRequest || PendingTrade;
            profile = book = receipt = guideProfile = null;
            Liveries = AccountLiveries = null;
            EquippedLivery = null;
            Supported = PendingTrade = PendingRequest = false;
            RecoveryRequired = awaitingFreshWelcome;
            pendingOperation = null;
            // A pending correlated command stays unknown (awaitingFreshWelcome above); its cid dies with the session.
            CorrelationAdmitted = MarketSupported = PilotSupported = CommandError = false;
            ClearMarket();
            PendingCid = null;
            TradeSequence = -1;
            Revision++;
            Note = "";
        }

        // Call after Negotiate on an accepted welcome. admitted comes from Session's stripped local flag.
        public void NegotiateCorrelation(bool admitted, bool marketAdmitted = false, bool pilotAdmitted = false)
        {
            ClearMarket();
            CorrelationAdmitted = admitted && Supported;
            PilotSupported = CorrelationAdmitted && pilotAdmitted;
            MarketSupported = CorrelationAdmitted && marketAdmitted;
            PendingCid = null;
            CommandError = false;
            cidCounter = 0;
            cidPrefix = Guid.NewGuid().ToString("N").Substring(0, 8);
        }

        void ResolveCommand()
        {
            PendingRequest = PendingTrade = false;
            PendingCid = null;
            pendingOperation = null;
            pendingMarket = null;
        }

        public void Negotiate(JObject protocol, string expectedCatalogHash)
        {
            Supported =
                (int?)protocol["minor"] >= 2
                && protocol["features"] is JArray features
                && features.ToObject<List<string>>().Contains("hub-services");
        }

        static long Count(JToken token, string name)
        {
            if (token == null || token.Type != JTokenType.Integer)
                throw new FormatException("Invalid server quantity: " + name);
            long value = token.Value<long>();
            if (value < 0 || value > 9007199254740991L)
                throw new FormatException("Invalid server quantity: " + name);
            return value;
        }

        static void ValidateCounts(JObject obj, string name)
        {
            if (!(obj[name] is JObject counts))
                throw new FormatException("Missing server inventory: " + name);
            foreach (var p in counts.Properties())
                Count(p.Value, p.Name);
        }

        void Data(JObject source, bool full)
        {
            ValidateCounts(source, "cargo");
            ValidateCounts(source, "vault");
            long seq = Count(source["tradeSeq"], "tradeSeq");
            Count(source["credits"], "credits");
            // Full pubProf omits live used/cap/st fields. Merge explicit server fields,
            // preserving the last authoritative cg extensions rather than replacing them with zeros.
            JObject next = profile == null ? new JObject() : (JObject)profile.DeepClone();
            foreach (var field in source.Properties())
                if (field.Name != "t" && field.Name != "receipt")
                    next[field.Name] = field.Value.DeepClone();
            profile = next;
            if (full) guideProfile = (JObject)source.DeepClone();
            else if (guideProfile != null)
                foreach (var field in source.Properties())
                    if (field.Name != "t" && field.Name != "receipt")
                        guideProfile[field.Name] = field.Value.DeepClone();
            TradeSequence = seq;
            EquippedLivery = (string)profile["equippedLivery"] ?? EquippedLivery;
            Revision++;
        }

        static JObject FitOf(JObject source) =>
            source?["fit"] is JObject fit ? (JObject)fit.DeepClone() : null;

        // Tolerant: a missing label or a non-string id never throws; it falls back to a generic phrase.
        static string FitItemName(JToken item)
        {
            if (item?.Type != JTokenType.String) return "new item";
            string id = (string)item;
            return !string.IsNullOrEmpty(id) && VerifiedFitCatalog.Labels.TryGetValue(id, out var label)
                ? label.Name
                : "new item";
        }

        // Sets Note only for a changed slot on a known previous fit; the first profile after sign-in is silent.
        void FitNote(JObject before, JObject after)
        {
            if (RecoveryRequired || before == null || after == null) return;
            foreach (string slot in FittedPresentation.Slots)
            {
                JToken oldItem = before[slot], newItem = after[slot];
                bool oldFilled = oldItem?.Type == JTokenType.String && !string.IsNullOrEmpty((string)oldItem);
                bool newFilled = newItem?.Type == JTokenType.String && !string.IsNullOrEmpty((string)newItem);
                if (oldFilled == newFilled && (!oldFilled || (string)oldItem == (string)newItem)) continue;
                if (newFilled)
                    Note = "Equipped " + FitItemName(newItem) + "."
                        + (oldFilled ? " Previous equipment returned to your vault." : "");
                else
                    Note = "Equipment returned to your vault.";
                return;
            }
        }

        public void Accept(JObject message)
        {
            string t = Text(message?["t"]);
            switch (t)
            {
                case "welcome":
                    Data((JObject)message["prof"], true);
                    if (awaitingFreshWelcome)
                    {
                        awaitingFreshWelcome = RecoveryRequired = false;
                        Note = "Reconnected. Check your inventory and Exchange orders before trying again.";
                    }
                    AccountLiveries = message["acct"]?["testerLiveries"] is JArray owned
                        ? (JArray)owned.DeepClone()
                        : new JArray();
                    Liveries = message["liveryCatalog"] is JArray l
                        ? (JArray)l.DeepClone()
                        : new JArray();
                    break;
                case "prof":
                    if (TradeSequence >= 0 && (long?)message["prof"]?["tradeSeq"] < TradeSequence)
                        break; // A delayed older snapshot cannot regress current-session inventory.
                    {
                        JObject oldFit = FitOf(profile);
                        Data((JObject)message["prof"], true);
                        FitNote(oldFit, FitOf(profile));
                    }
                    // Other same-pilot handlers also publish prof. Not a service ACK.
                    break;
                case "cg":
                    if (TradeSequence >= 0 && (long?)message["tradeSeq"] < TradeSequence)
                        break;
                    {
                        JObject oldFit = FitOf(profile);
                        Data(message, false);
                        FitNote(oldFit, FitOf(profile));
                    }
                    if (message["receipt"] is JObject r)
                    {
                        ValidateCounts(r, "items");
                        Count(r["xp"], "xp");
                        // cg can precede the confirming m. Retain it until authoritative dock display,
                        // rather than losing a valid automatic unload receipt due to frame ordering.
                        receipt = (JObject)r.DeepClone();
                    }
                    if (pendingMarket != null && !pendingMarket.Received && PendingTrade && MatchesCommand(message))
                        pendingMarket.Cargo = SettlementMatchesProfile();
                    // Only legacy sequenced services acknowledge by cargo. Correlated
                    // commands own the lane until their final cdone, even across cg.
                    if (!CorrelationAdmitted && PendingTrade && TradeSequence >= expectedTrade)
                        ResolveCommand();
                    break;
                case "orderBook":
                    if (!(message["rows"] is JArray rows) || rows.Count > 20)
                        throw new FormatException("Invalid order book");
                    foreach (JObject row in rows)
                    {
                        Count(row["price"], "price");
                        Count(row["left"], "left");
                        if ((string)row["side"] != "buy" && (string)row["side"] != "sell")
                            throw new FormatException("Invalid order side");
                    }
                    book = (JObject)message.DeepClone();
                    if (!CorrelationAdmitted && pendingOperation == "postBook" && !RecoveryRequired && !PendingTrade)
                        ResolveCommand();
                    Revision++;
                    break;
                case "liveryEquipped":
                    if (message["error"] != null)
                    {
                        if (!RecoveryRequired) Note = (string)message["error"];
                    }
                    else
                    {
                        EquippedLivery = (string)message["id"];
                        if (profile != null) profile["equippedLivery"] = EquippedLivery;
                        if (guideProfile != null) guideProfile["equippedLivery"] = EquippedLivery;
                        Revision++;
                        if (!RecoveryRequired)
                            Note = string.IsNullOrEmpty(EquippedLivery)
                                ? "Saved hull finish restored."
                                : "Livery equipped across your fleet.";
                    }
                    // This server-owned livery display is not a cross-op receipt.
                    break;
                case "dockMarket":
                    if (pendingMarket != null && !pendingMarket.Received && MatchesCommand(message)
                        && ValidMarketReply(message))
                    {
                        pendingMarket.Received = true;
                        marketReply = (JObject)message.DeepClone();
                        if (!PendingTrade) quoteSentAt = sentAt;
                        MarketRevision++;
                    }
                    break;
                case "cdone":
                    if (MatchesCommand(message) && (message["err"] == null || message["err"].Type == JTokenType.Boolean))
                    {
                        CommandError = (bool?)message["err"] == true;
                        if (CommandError)
                            Note = "That did not go through. Check your inventory and credits, then try again.";
                        if (pendingMarket != null) FinishMarket();
                        ResolveCommand();
                    }
                    break;
                case "note":
                    if (CorrelationAdmitted && PendingCid != null && !RecoveryRequired
                        && pendingOperation != "dockQuote" && pendingOperation != "dockTrade"
                        && message["err"]?.Type == JTokenType.String && (string)message["err"] == "bad-cid"
                        && message["cid"] == null && Text(message["op"]) == pendingOperation)
                    {
                        // Server did not execute the command and sends no cdone.
                        ResolveCommand();
                        CommandError = true;
                        Note = "That did not go through. Nothing was changed.";
                        break;
                    }
                    if (!RecoveryRequired && Text(message["msg"]) is string note)
                    {
                        Note = note;
                        if (pendingMarket != null && MatchesCommand(message) && Label(message["msg"], 512))
                            pendingMarket.Rejection = note;
                    }
                    // An uncorrelated note cannot dismiss an unknown-result warning.
                    break;
            }
        }

        // One market command in the shared station lane. Expected amounts are for
        // checking the correlated cg and receipt only; never write them to Profile.
        sealed class MarketCommand
        {
            public string Id, Side, Item, Name, Rejection;
            public long Units, Unit, Total, Credits, Stock;
            public bool Cargo, Received;
        }

        const long MaxSafe = 9007199254740991L;
        // Dockbot v1 safety limits, independent of its price policy. A board can
        // advertise smaller limits (balance, inventory, supply), never larger.
        const int MaterialUnits = 250, MaterialCredits = 10000, FishUnits = 10000, FishCredits = 1000000;
        const int QuoteMs = 30000;
        static string Text(JToken token) => token?.Type == JTokenType.String ? (string)token : null;
        static bool Label(JToken token, int limit = 128)
        {
            string value = Text(token);
            if (string.IsNullOrWhiteSpace(value) || value.Length > limit) return false;
            foreach (char c in value) if (char.IsControl(c)) return false;
            return true;
        }
        static bool QuoteId(JToken token) => Text(token) is string id && id.Length == 36
            && Guid.TryParseExact(id, "D", out var parsed) && parsed != Guid.Empty;
        static bool Amount(JToken token, long expected) => SafeUnits(token, out long value) && value == expected;
        internal static bool IsMarketRequest(JObject request) => Text(request?["t"]) == "dockQuote"
            || Text(request?["t"]) == "dockTrade";
        bool MatchesCommand(JObject message) => CorrelationAdmitted && !RecoveryRequired && PendingCid != null
            && Text(message["cid"]) == PendingCid;

        void ClearMarket()
        {
            // Takeoff retires display authority, not the station lane. A delayed
            // completion can finish its command but cannot restore an old board.
            pendingMarket = null;
            if (marketReply == null) return;
            marketReply = null;
            MarketRevision++;
        }

        void FinishMarket()
        {
            if (!pendingMarket.Received || CommandError)
            {
                CommandError = true;
                Note = pendingMarket.Rejection ?? "No valid Hub Market quote. Refresh prices.";
                if (PendingTrade && (pendingMarket.Rejection == null || pendingMarket.Cargo))
                {
                    RecoveryRequired = true;
                    Note = "Trade result unknown. Reconnect and check your Hub Market receipt before trading again.";
                }
                ClearMarket();
            }
            else if (!(bool)marketReply["ok"])
            {
                CommandError = true;
                Note = Text(marketReply["msg"]);
            }
        }

        bool ValidOffer(JObject offer)
        {
            if (offer == null || !QuoteId(offer["id"]) || !Amount(offer["ttlMs"], QuoteMs)
                || !Amount(offer["seq"], TradeSequence) || !SafeUnits(offer["credits"], out long credits)
                || !Amount(profile["credits"], credits) || !(offer["rows"] is JArray rows)
                || rows.Count == 0 || rows.Count > 128 || offer["canSellAll"]?.Type != JTokenType.Boolean)
                return false;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long count = 0, total = 0;
            foreach (var token in rows)
            {
                if (!(token is JObject row) || !Label(row["item"], 64) || !Label(row["name"])
                    || !Label(row["reason"], 512) || !Label(row["use"], 512)) return false;
                string item = Text(row["item"]), kind = Text(row["kind"]), supply = Text(row["supply"]);
                if (item == "all" || !seen.Add(item) || (kind != "ore" && kind != "salvage" && kind != "fish")
                    || (supply != "empty" && supply != "thin" && supply != "normal" && supply != "fixed")
                    || !SafeUnits(row["stock"], out long stock) || !Amount(profile["vault"][item], stock)
                    || !SafeUnits(row["ask"], out long ask) || !SafeUnits(row["bid"], out long bid) || bid == 0
                    || !SafeUnits(row["maxBuy"], out long buy) || !SafeUnits(row["maxSell"], out long sell)
                    || sell > stock || sell > (MaxSafe - credits) / bid || buy > MaxSafe - stock
                    || (ask == 0 ? buy != 0 : ask <= bid || buy > credits / ask)) return false;
                if (kind != "fish")
                {
                    if (buy > MaterialUnits || sell > MaterialUnits || ask * buy > MaterialCredits
                        || bid * sell > MaterialCredits) return false;
                    continue;
                }
                if (ask != 0 || supply != "fixed" || sell > FishUnits || bid * sell > FishCredits
                    || stock > MaxSafe - count || stock > (MaxSafe - total) / bid)
                    return false;
                count += stock;
                total += stock * bid;
            }
            return Amount(offer["fishCount"], count) && Amount(offer["fishTotal"], total)
                && (!(bool)offer["canSellAll"] || (count > 0 && count <= FishUnits
                    && total <= FishCredits && total <= MaxSafe - credits));
        }

        MarketCommand PrepareTrade(JObject request, double now)
        {
            if (!(marketReply?["offer"] is JObject offer) || now < quoteSentAt || now - quoteSentAt >= QuoteMs / 1000d
                || Text(request["quote"]) != Text(offer["id"]) || !ValidOffer(offer)
                || !SafeUnits(request["n"], out long n) || n == 0) return null;
            string side = Text(request["side"]), item = Text(request["item"]);
            if (side != "buy" && side != "sell") return null;
            var trade = new MarketCommand { Id = Text(offer["id"]), Item = item, Side = side, Units = n };
            long credits = (long)offer["credits"];
            if (item == "all")
            {
                if (side != "sell" || !(bool)offer["canSellAll"] || !Amount(offer["fishCount"], n)) return null;
                trade.Total = (long)offer["fishTotal"];
                trade.Credits = credits + trade.Total;
                return trade;
            }
            foreach (JObject row in (JArray)offer["rows"])
            {
                if (Text(row["item"]) != item) continue;
                bool buy = side == "buy";
                if (n > (long)row[buy ? "maxBuy" : "maxSell"]) return null;
                trade.Name = Text(row["name"]);
                trade.Unit = (long)row[buy ? "ask" : "bid"];
                trade.Total = trade.Unit * n; // bounded by ValidOffer, including post-trade balances
                trade.Credits = credits + (buy ? -trade.Total : trade.Total);
                trade.Stock = (long)row["stock"] + (buy ? n : -n);
                return trade;
            }
            return null;
        }

        bool SettlementMatchesProfile()
        {
            if (TradeSequence != expectedTrade || !Amount(profile["credits"], pendingMarket.Credits)) return false;
            foreach (JObject row in (JArray)marketReply["offer"]["rows"])
            {
                string item = Text(row["item"]);
                long expected = item == pendingMarket.Item ? pendingMarket.Stock
                    : pendingMarket.Item == "all" && Text(row["kind"]) == "fish" ? 0 : (long)row["stock"];
                if (!Amount(profile["vault"][item], expected)) return false;
            }
            return true;
        }

        bool ValidReceipt(JObject value, JObject currentOffer = null)
        {
            if (value == null || !QuoteId(value["id"]) || !Label(value["name"]) || !Label(value["item"], 64)
                || !SafeUnits(value["seq"], out long seq) || seq == 0 || seq > TradeSequence
                || !SafeUnits(value["unit"], out long unit) || !SafeUnits(value["n"], out long n) || n == 0
                || !SafeUnits(value["total"], out long total) || total == 0
                || !SafeUnits(value["stock"], out long stock) || !SafeUnits(value["credits"], out long credits))
                return false;
            string side = Text(value["side"]), item = Text(value["item"]);
            if (side != "buy" && side != "sell") return false;
            if (item == "all")
            {
                if (side != "sell" || unit != 0 || stock != 0) return false;
            }
            else if (profile["vault"][item] == null || unit == 0 || n > MaxSafe / unit || n * unit != total)
                return false;
            // A persisted receipt may predate today's stock and prices. Only
            // materials are always listed; sold-out fish disappear from the board.
            if (currentOffer != null)
            {
                if (Text(value["id"]) == Text(currentOffer["id"])) return false;
                bool material = false;
                foreach (JObject row in (JArray)currentOffer["rows"])
                    if (Text(row["item"]) == item)
                    {
                        material = Text(row["kind"]) != "fish";
                        if (Text(row["name"]) != Text(value["name"])) return false;
                        break;
                    }
                if (n > (material ? MaterialUnits : FishUnits) || total > (material ? MaterialCredits : FishCredits))
                    return false;
                return side == "buy" ? material && stock >= n && credits <= MaxSafe - total
                    : credits >= total && n <= MaxSafe - stock;
            }
            var trade = pendingMarket;
            return trade.Cargo && SettlementMatchesProfile() && seq == expectedTrade
                && Text(value["id"]) == trade.Id && side == trade.Side && item == trade.Item
                && (item == "all" || Text(value["name"]) == trade.Name) && n == trade.Units
                && unit == trade.Unit && total == trade.Total && credits == trade.Credits && stock == trade.Stock;
        }

        bool ValidMarketReply(JObject message)
        {
            if (Text(message["op"]) != (PendingTrade ? "trade" : "quote")
                || message["ok"]?.Type != JTokenType.Boolean || !Label(message["msg"], 512)) return false;
            if (!(bool)message["ok"]) return !pendingMarket.Cargo && message["offer"] == null
                && message["receipt"] == null && message["last"] == null;
            if (PendingTrade) return message["offer"] == null && message["last"] == null
                && ValidReceipt(message["receipt"] as JObject);
            return message["receipt"] == null && message["offer"] is JObject offer && ValidOffer(offer)
                && (message["last"] == null || message["last"].Type == JTokenType.Null
                    || ValidReceipt(message["last"] as JObject, offer));
        }

        // A quote and its request are bound to one detached, last-received book row.
        // Server escrow, current availability, payout and success remain authoritative.
        public sealed class FillQuote
        {
            readonly JObject request;
            internal FillQuote(string reason, long gross = 0, long tax = 0, JObject request = null)
            {
                Reason = reason;
                Gross = gross;
                Tax = tax;
                this.request = request;
            }
            public bool Allowed => request != null;
            public string Reason { get; }
            public long Gross { get; }
            public long Tax { get; }
            public long Proceeds => Allowed && request["minProceeds"] != null ? Gross - Tax : 0;
            public JObject Request => request == null ? null : (JObject)request.DeepClone();
        }

        static bool SafeUnits(JToken token, out long value)
        {
            value = 0;
            return token?.Type == JTokenType.Integer
                && long.TryParse(token.ToString(Newtonsoft.Json.Formatting.None), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out value)
                && value <= 9007199254740991L;
        }

        static bool KnownItem(JToken item, JArray vaultKeys)
        {
            if (item?.Type != JTokenType.String || vaultKeys == null
                || string.IsNullOrEmpty((string)item)) return false;
            foreach (JToken key in vaultKeys)
                if (key.Type == JTokenType.String && (string)key == (string)item) return true;
            return false;
        }

        // Source S.marketTax(gross, prior) carries rounded tax across partial fills.
        // Missing filledGross is not zero: the browser payout floor is unknown.
        public static FillQuote QuoteFill(JObject row, long units, long nowMs, JArray vaultKeys)
        {
            if (row == null || row["id"]?.Type != JTokenType.String
                || string.IsNullOrWhiteSpace((string)row["id"])
                || !KnownItem(row["item"], vaultKeys)
                || row["mine"]?.Type != JTokenType.Boolean || (bool)row["mine"]
                || !SafeUnits(row["left"], out long left) || left < 1 || left > 10000
                || units < 1 || units > 10000 || units > left
                || !SafeUnits(row["price"], out long price) || price < 1 || price > 1000000
                || !SafeUnits(row["until"], out long until) || until > 253402300799999L
                || nowMs < 0 || nowMs >= until)
                return new FillQuote("Listing unavailable. Refresh listings.");
            string side = row["side"]?.Type == JTokenType.String ? (string)row["side"] : null;
            if (side != "buy" && side != "sell")
                return new FillQuote("Listing unavailable. Refresh listings.");
            long gross = units * price; // bounded by 10000 × 1000000
            var request = new JObject { ["t"] = "postOrder", ["action"] = "fill",
                ["id"] = (string)row["id"], ["n"] = units };
            if (side == "sell")
            {
                // The source book normally includes zero even for a sell listing.
                // An explicitly malformed cumulative value never becomes a quote.
                if (row["filledGross"] != null && !SafeUnits(row["filledGross"], out _))
                    return new FillQuote("Listing unavailable. Refresh listings.");
                return new FillQuote("", gross, 0, request);
            }
            if (!SafeUnits(row["filledGross"], out long prior)
                || prior > 9007199254740991L - gross)
                return new FillQuote("Listing unavailable. Refresh listings.");
            long tax = (prior + gross + 19) / 20 - (prior + 19) / 20;
            request["minProceeds"] = gross - tax;
            return new FillQuote("", gross, tax, request);
        }

        public static JObject FillRequest(JObject row, long units, long nowMs, JArray vaultKeys) =>
            QuoteFill(row, units, nowMs, vaultKeys).Request;

        public void LeaveDock()
        {
            receipt = book = null;
            ClearMarket();
        }

        public static bool IsDriftWreckPlot(JObject request) =>
            request != null
            && Text(request["t"]) == "workshopItem"
            && Text(request["action"]) == "plot"
            && Text(request["item"]) == "wreckLead";

        public bool TryRequest(
            JObject request,
            bool docked,
            bool connected,
            double now,
            out JObject wire,
            bool canPlotInSector = false,
            bool pilotSetup = false
        )
        {
            wire = null;
            if (request == null) return false;
            string t = Text(request["t"]);
            bool allowedLocation = docked || (canPlotInSector && IsDriftWreckPlot(request))
                || (pilotSetup && t == "setPilot");
            if (!Supported || !allowedLocation || !connected || profile == null || !Operations.Contains(t))
                return false;
            if (PendingRequest || PendingTrade || PendingCid != null || RecoveryRequired)
                return false;
            MarketCommand market = null;
            if (t == "setPilot" || t == "equipDashboard")
            {
                if (!PilotSupported || !CorrelationAdmitted || double.IsNaN(now) || double.IsInfinity(now)) return false;
                wire = PilotStyle.Command(guideProfile, request, t);
                if (wire == null) return false;
                Note = "";
            }
            else if (IsMarketRequest(request))
            {
                if (!MarketSupported || !CorrelationAdmitted || !docked || double.IsNaN(now) || double.IsInfinity(now))
                    return false;
                market = t == "dockQuote" ? new MarketCommand() : PrepareTrade(request, now);
                if (market == null) return false;
                wire = new JObject { ["t"] = t };
                if (t == "dockTrade")
                {
                    wire["quote"] = market.Id;
                    wire["side"] = market.Side;
                    wire["item"] = market.Item;
                    wire["n"] = market.Units;
                }
            }
            else wire = (JObject)request.DeepClone();
            if (t == "postOrder" || t == "workshopItem" || t == "dockTrade" || t == "craft" || t == "refine")
            {
                if (TradeSequence < 0 || TradeSequence >= 9007199254740991L)
                {
                    wire = null;
                    return false;
                }
                expectedTrade = TradeSequence + 1;
                wire["seq"] = expectedTrade;
                PendingTrade = true;
            }
            PendingRequest = true;
            pendingMarket = market;
            pendingOperation = t;
            sentAt = now;
            CommandError = false;
            if (CorrelationAdmitted)
            {
                PendingCid = cidPrefix + "-" + (++cidCounter);
                wire["cid"] = PendingCid;
                return true;
            }
            if (t != "postBook" && t != "postOrder" && t != "workshopItem")
            {
                // Original Node sends no correlation ID for these mutating paths;
                // even an apparently matching prof/cg/note may belong to another writer.
                RecoveryRequired = true;
                Note = "No reply from the station. Reconnect before trying again.";
            }
            return true;
        }

        public void Tick(double now)
        {
            if (PendingRequest && !RecoveryRequired && now - sentAt > 8)
            {
                // Reconnect refreshes the authoritative sequence. Never guess whether a debit happened.
                RecoveryRequired = true;
                Note =
                    "No reply from the station. Reconnect before trying again.";
            }
        }
    }
}
