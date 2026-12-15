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
            "refine",
            "postBook",
            "postOrder",
            "workshopItem",
            "equipLivery",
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
            CorrelationAdmitted = CommandError = false;
            PendingCid = null;
            TradeSequence = -1;
            Revision++;
            Note = "";
        }

        // Call after Negotiate on an accepted welcome. admitted comes from Session's stripped local flag.
        public void NegotiateCorrelation(bool admitted)
        {
            CorrelationAdmitted = admitted && Supported;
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
        }

        public void Negotiate(JObject protocol, string expectedCatalogHash)
        {
            Supported =
                (int?)protocol["minor"] >= 2
                && protocol["features"] is JArray features
                && features.ToObject<List<string>>().Contains("hub-services")
                && !string.IsNullOrEmpty(expectedCatalogHash)
                && (string)protocol["catalogHash"] == expectedCatalogHash;
            if ((int?)protocol["minor"] >= 2 && !Supported)
                Note =
                    "Station catalog mismatch; Hub services disabled. Rebuild from the reviewed source.";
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
            string t = (string)message["t"];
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
                    if (PendingTrade && TradeSequence >= expectedTrade)
                    {
                        PendingTrade = false;
                        PendingRequest = false;
                    }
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
                    if (pendingOperation == "postBook" && !RecoveryRequired && !PendingTrade) PendingRequest = false;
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
                case "cdone":
                    // Only the exact pending cid on an admitting session resolves; never while recovery is required.
                    if (CorrelationAdmitted && PendingCid != null && !RecoveryRequired
                        && message["cid"]?.Type == JTokenType.String && (string)message["cid"] == PendingCid)
                    {
                        bool failed = message["err"]?.Type == JTokenType.Boolean && (bool)message["err"];
                        ResolveCommand();
                        CommandError = failed;
                        if (failed)
                            Note = "That did not go through. Check your inventory and credits, then try again.";
                    }
                    break;
                case "note":
                    if (CorrelationAdmitted && PendingCid != null && !RecoveryRequired
                        && message["err"]?.Type == JTokenType.String && (string)message["err"] == "bad-cid"
                        && message["cid"] == null && (string)message["op"] == pendingOperation)
                    {
                        // Server did not execute the command and sends no cdone.
                        ResolveCommand();
                        CommandError = true;
                        Note = "That did not go through. Nothing was changed.";
                        break;
                    }
                    if (!RecoveryRequired) Note = (string)message["msg"];
                    // An uncorrelated note cannot dismiss an unknown-result warning.
                    break;
            }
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
        }

        public static bool IsDriftWreckPlot(JObject request) =>
            request != null
            && (string)request["t"] == "workshopItem"
            && (string)request["action"] == "plot"
            && (string)request["item"] == "wreckLead";

        public bool TryRequest(
            JObject request,
            bool docked,
            bool connected,
            double now,
            out JObject wire,
            bool canPlotInSector = false
        )
        {
            wire = null;
            if (request == null) return false;
            string t = (string)request["t"];
            bool allowedLocation = docked || (canPlotInSector && IsDriftWreckPlot(request));
            if (!Supported || !allowedLocation || !connected || profile == null || !Operations.Contains(t))
                return false;
            if (PendingRequest || PendingTrade || RecoveryRequired)
                return false;
            wire = (JObject)request.DeepClone();
            if (t == "postOrder" || t == "workshopItem")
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
