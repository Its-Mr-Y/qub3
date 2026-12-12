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
        public long TradeSequence { get; private set; } = -1;
        public int Revision { get; private set; }
        long expectedTrade;
        double sentAt;

        public void Reset()
        {
            profile = book = receipt = guideProfile = null;
            Liveries = AccountLiveries = null;
            EquippedLivery = null;
            Supported = PendingTrade = PendingRequest = false;
            TradeSequence = -1;
            Revision++;
            Note = "";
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

        public void Accept(JObject message)
        {
            string t = (string)message["t"];
            switch (t)
            {
                case "welcome":
                    Data((JObject)message["prof"], true);
                    AccountLiveries = message["acct"]?["testerLiveries"] is JArray owned
                        ? (JArray)owned.DeepClone()
                        : new JArray();
                    Liveries = message["liveryCatalog"] is JArray l
                        ? (JArray)l.DeepClone()
                        : new JArray();
                    break;
                case "prof":
                    Data((JObject)message["prof"], true);
                    PendingRequest = false;
                    break;
                case "cg":
                    Data(message, false);
                    if (message["receipt"] is JObject r)
                    {
                        ValidateCounts(r, "items");
                        Count(r["xp"], "xp");
                        // cg can precede the confirming m. Retain it until authoritative dock display,
                        // rather than losing a valid automatic unload receipt due to frame ordering.
                        receipt = (JObject)r.DeepClone();
                    }
                    if (PendingTrade && TradeSequence >= expectedTrade)
                        PendingTrade = false;
                    PendingRequest = false;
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
                    PendingRequest = false;
                    Revision++;
                    break;
                case "liveryEquipped":
                    if (message["error"] != null)
                        Note = (string)message["error"];
                    else
                        EquippedLivery = (string)message["id"];
                    PendingRequest = false;
                    break;
                case "note":
                    Note = (string)message["msg"];
                    PendingRequest = false;
                    break;
            }
        }

        public void LeaveDock()
        {
            receipt = book = null;
        }

        public bool TryRequest(
            JObject request,
            bool docked,
            bool connected,
            double now,
            out JObject wire
        )
        {
            wire = null;
            string t = (string)request["t"];
            if (!Supported || !docked || !connected || profile == null || !Operations.Contains(t))
                return false;
            if (PendingRequest || PendingTrade)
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
            sentAt = now;
            return true;
        }

        public void Tick(double now)
        {
            if (PendingRequest && now - sentAt > 8)
            {
                // Reconnect refreshes the authoritative sequence. Never guess whether a debit happened.
                Note =
                    "Service response delayed. Reconnect to refresh before another request; nothing is retried automatically.";
            }
        }
    }
}
