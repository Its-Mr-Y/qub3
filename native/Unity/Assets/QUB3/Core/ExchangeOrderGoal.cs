using System;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Port of the browser's pinned buy-order hauling goal (_market.js saveOrderGoal/orderGoalText).
    // Pure display state; the server stays authoritative for orders, escrow and fills.
    public sealed class ExchangeOrderGoal
    {
        public static readonly string[] SortKeys = { "best", "low", "high", "quantity", "expiry", "newest", "item" };
        public static readonly string[] SortLabels =
        {
            "Best unit price by side", "Unit price: low to high", "Unit price: high to low", "Largest quantity", "Expiring soonest", "Newest first", "Item name: A–Z",
        };

        public string Id { get; private set; }
        public string Item { get; private set; }
        public long Left { get; private set; }
        public long Until { get; private set; }
        public bool Active => !string.IsNullOrEmpty(Id);

        public bool Pin(JObject order)
        {
            if (order == null || (string)order["side"] != "buy" || (order["mine"]?.Type == JTokenType.Boolean && (bool)order["mine"]))
                return false;
            if (order["id"]?.Type != JTokenType.String || order["item"]?.Type != JTokenType.String) return false;
            Id = (string)order["id"];
            Item = (string)order["item"];
            Left = Num(order["left"]);
            Until = Num(order["until"]);
            return true;
        }

        public void Clear()
        {
            Id = null;
            Item = null;
            Left = 0;
            Until = 0;
        }

        // Payload StationUI keeps in PlayerPrefs per pilot; "" when nothing is pinned.
        public string Serialize()
        {
            if (!Active) return "";
            return new JObject { ["id"] = Id, ["item"] = Item, ["left"] = Left, ["until"] = Until }
                .ToString(Newtonsoft.Json.Formatting.None);
        }

        // Restores a Serialize payload. Missing, malformed or incomplete input leaves the goal cleared.
        public bool Restore(string payload)
        {
            Clear();
            if (string.IsNullOrEmpty(payload)) return false;
            try
            {
                var o = JObject.Parse(payload);
                if (o["id"]?.Type != JTokenType.String || o["item"]?.Type != JTokenType.String) return false;
                string id = (string)o["id"], item = (string)o["item"];
                if (id.Length == 0 || item.Length == 0) return false;
                Id = id;
                Item = item;
                Left = Num(o["left"]);
                Until = Num(o["until"]);
                return true;
            }
            catch (Newtonsoft.Json.JsonException)
            {
                Clear();
                return false;
            }
        }

        // Mirrors the 'orderBook' handler: a reply for the pinned order refreshes it or marks it closed.
        public void ApplyBook(JObject book)
        {
            if (!Active || book == null || (string)book["orderId"] != Id) return;
            var row = (book["rows"] as JArray)?.Count > 0 ? book["rows"][0] as JObject : null;
            if (row != null && (string)row["id"] == Id)
            {
                Left = Num(row["left"]);
                Until = Num(row["until"]);
            }
            else Left = 0;
        }

        public bool Closed(long nowMs) => Left <= 0 || nowMs >= Until;

        public string Text(long have, bool vault, Func<string, string> name, long nowMs)
        {
            if (!Active) return "";
            string label = name != null ? name(Item) : Item;
            if (Closed(nowMs)) return label + " · order closed";
            return label + (vault ? " in vault" : " aboard") + " · " + have + "/" + Left;
        }

        static long Num(JToken t) =>
            t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) ? (long)t : 0;
    }
}
