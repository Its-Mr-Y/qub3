using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// Feed accepted station facts into the actual market Layout/Repaint/button path.
// No socket, Unity runtime or speculative credit changes in the screen under test.
partial class Probe
{
    class Station
    {
        public bool PendingRequest, PendingTrade, RecoveryRequired, MarketSupported = true;
        public long TradeSequence;
        public int MarketRevision, Revision;
        public bool CorrelationAdmitted => true;
        public JObject MarketReply;
    }
    class Session { public int Generation = 1; public bool Connected = true; }
    class Game
    {
        public Station Station = new();
        public Session Session = new();
        public int Generation = 1;
        public bool Docked = true, LocalAlive = true, Playing = true, Fatal = false;
    }
    JObject profile = new() { ["credits"] = 512, ["vault"] = new JObject { ["ferrite"] = 3, ["fish1"] = 2, ["fish2"] = 1 } };
    List<JObject> sent = new();
    List<string> labels = new();
    GUIStyle h3 = new(), text = new(), bold = new(), seg = new(), btn = new(), btnGold = new(),
        btnPri = new(), small = new(), btnText = new(), stnote = new(), board = new(), money = new(), field = new(), itemName = new();
    bool Send(JObject request)
    {
        sent.Add(request);
        game.Station.PendingRequest = true;
        game.Station.PendingTrade = (string)request["t"] == "dockTrade";
        return true;
    }
    static void RowStart() { }
    static void RowEnd() { }
    static void Divider(Color color) { }
    static void Fill(Rect r, Color c, int radius) { }
    static void OrderIcon(string item) { }
    static Color Mix(Color a, Color b, float t) => a;
    static float Column(float width, int columns, float gap) => (float)Math.Floor((width - gap * (columns - 1)) / columns);
    void Text(string line, GUIStyle style, params GUILayoutOption[] options) => labels.Add(line);
    void Frame(string id = null)
    {
        activate = id;
        void Board() { if (marketOpen) HubMarket(); }
        Layout(Board);
        if (deferred.Count > 0) Layout(Board);
        labels.Clear();
        if (marketOpen) Paint(HubMarket);
    }
    void Reply(JObject reply)
    {
        game.Station.MarketReply = reply;
        game.Station.MarketRevision++;
        game.Station.PendingRequest = game.Station.PendingTrade = false;
        Frame();
    }
    void Quote(string id, int price = 32, JObject last = null)
    {
        var rows = new JArray();
        void Row(string key, string name, string kind, int ask, int bid)
        {
            long stock = Vault(key);
            rows.Add(new JObject
            {
                ["item"] = key, ["name"] = name, ["kind"] = kind, ["stock"] = stock,
                ["ask"] = ask, ["bid"] = bid, ["maxSell"] = stock,
                ["maxBuy"] = ask > 0 ? Number(profile["credits"]) / ask : 0,
                ["use"] = "Workshop", ["reason"] = "Test terms"
            });
        }
        Row("ferrite", "Ferrite", "ore", price, 1);
        Row("scrap", "Scrap", "salvage", 48, 1);
        Row("fish1", "Minnow", "fish", 0, 4);
        Row("fish2", "Ray", "fish", 0, 12);
        Reply(new JObject
        {
            ["op"] = "quote", ["ok"] = true, ["last"] = last,
            ["offer"] = new JObject
            {
                ["id"] = id, ["ttlMs"] = 30000, ["seq"] = game.Station.TradeSequence,
                ["credits"] = profile["credits"], ["rows"] = rows,
                ["fishCount"] = 3, ["fishTotal"] = 20, ["canSellAll"] = true
            }
        });
    }
    string vaultSelected;
    FishBuyerPresentation fish;
    int fishRevision = -1;
    static JObject Catalog = new()
    {
        ["FISH_KEYS"] = new JArray("fish1", "fish2"),
        ["FISH"] = new JObject
        {
            ["fish1"] = new JObject { ["n"] = "Minnow", ["r"] = "common", ["v"] = 10 },
            ["fish2"] = new JObject { ["n"] = "Ray", ["r"] = "rare", ["v"] = 30 }
        },
        ["fishPrices"] = new JObject { ["fish1"] = 4, ["fish2"] = 12 }
    };
    GUIStyle note = new(), rowA = new(), rowB = new();
    static string H(Color color) => "#ffffff";
    bool Sell(string key, bool all) => Send(fish.Request(key, all));

    void CheckLegacyFish()
    {
        void Legacy(string id = null)
        {
            activate = id;
            Layout(SellFish);
            if (deferred.Count > 0) Layout(SellFish);
            Paint(SellFish);
        }
        game.Station.MarketSupported = false;
        SetTab(3);
        marketOpen = true;
        sent.Clear();
        Legacy("sell:fish2");
        Check(sent.Count == 1 && (string)sent.Last()["k"] == "fish2" && (long)sent.Last()["n"] == 1,
            "old server keeps immediate single-species sale");
        game.Station.PendingRequest = false;
        Legacy("sellall:fish1");
        Legacy("fish:confirm");
        Check(sent.Count == 1 && legacyFishReview != null, "legacy bulk requires deliberate review");
        Time.realtimeSinceStartupAsDouble++;
        game.Station.Revision++;
        Legacy("fish:confirm");
        Check(sent.Count == 1 && legacyFishReview == null, "legacy changed profile retires review");
        Legacy("sellfish:all");
        Time.realtimeSinceStartupAsDouble++;
        Legacy(); Legacy("fish:confirm");
        Check(sent.Count == 2 && (string)sent.Last()["t"] == "sell" && (string)sent.Last()["k"] == "all" && sent.Last()["n"] == null,
            "legacy bulk stays fish-only with original wire shape");
    }

    void MarketChecks()
    {
        SetTab(2);
        workshopTab = 0;
        Paint(WorkshopStrip);
        for (int i = 0; i < 4; i++) NavigateStation(1, false);
        Check(focusedId == "wtab:sell", "arrows and pad reach Hub Market through existing tab key");
        NavigateStation(0, true);
        Layout(WorkshopStrip); Layout(WorkshopStrip);
        Check(marketOpen && tab == 3, "Enter/A opens Hub Market without changing page indices");
        contentWidth = 1020;
        Time.realtimeSinceStartupAsDouble = 10;
        Frame(); Frame();
        Check(sent.Count == 1 && (string)sent[0]["t"] == "dockQuote", "entry auto-quotes once");
        Quote("a");
        Check(labels.Any(l => l.Contains("Balance: 512 → 480")) && ids.Contains("market:trade"), "default Ferrite preview");
        Frame("market:ten");
        Frame("market:trade");
        Check(sent.Count == 1 && market.Review && focusedId == "market:back", "large purchase opens safe review");
        Frame("market:confirm");
        Check(sent.Count == 1 && !ids.Contains("market:confirm"), "reject immediate second activation");
        Time.realtimeSinceStartupAsDouble += .5;
        Frame();
        Check(ids.Contains("market:confirm") && CancelMarketReview(), "Esc/B cancels a settled review screen");
        Frame(); Frame("market:trade");
        Time.realtimeSinceStartupAsDouble = 40;
        Frame("market:confirm");
        Check(sent.Count == 2 && !market.Review && !game.Station.PendingTrade, "clock expiry drops confirmation, requests fresh terms only");
        Quote("b", 24);
        Frame("market:confirm");
        Check(sent.Count == 2, "expired confirmation cannot attach to replacement quote");
        Frame("market:trade");
        Time.realtimeSinceStartupAsDouble += .5;
        Frame(); Frame("market:confirm"); Frame("market:confirm");
        Check(sent.Count == 3 && (string)sent.Last()["t"] == "dockTrade" && (string)sent.Last()["item"] == "ferrite"
            && (long)sent.Last()["n"] == 11 && (string)sent.Last()["quote"] == "b", "one exact reviewed purchase");
        Check(Number(profile["credits"]) == 512 && Vault("ferrite") == 3, "never debit locally");
        var receipt = new JObject { ["seq"] = 1, ["item"] = "ferrite", ["side"] = "buy", ["n"] = 11, ["name"] = "Ferrite", ["unit"] = 24,
            ["total"] = 264, ["stock"] = 14, ["credits"] = 248 };
        game.Station.TradeSequence++;
        profile["vault"]["ferrite"] = 14;
        profile["credits"] = 248;
        Reply(new JObject { ["op"] = "trade", ["ok"] = true, ["receipt"] = receipt });
        Check(sent.Count == 4 && (string)sent.Last()["t"] == "dockQuote" && ids.Contains("market:vault"), "receipt immediately available while refreshing");
        Quote("c", last: receipt);
        Check(labels.Any(l => l.Contains("Bought 11 × Ferrite")) && market.Units == "1", "receipt survives refresh with safe count");
        contentWidth = 410;
        Time.realtimeSinceStartupAsDouble += .5;
        Frame("market:sell");
        Check(market.Selected == "fish1" && !ids.Contains("market:item:scrap"), "compact sell defaults to owned fish, hides unowned materials");
        Frame("market:fish"); Frame("market:allfish"); Frame("market:trade");
        Check(market.Review && labels.Any(l => l.Contains("Sell 3 fish") && l.Contains("20 cr")), "fish-only aggregate payout");
        Time.realtimeSinceStartupAsDouble += .5;
        Frame(); Frame("market:confirm");
        Check(sent.Count == 5 && (string)sent.Last()["side"] == "sell" && (string)sent.Last()["item"] == "all"
            && (long)sent.Last()["n"] == 3, "all fish includes exact count");
        Reply(new JObject { ["op"] = "trade", ["ok"] = false, ["msg"] = "Terms changed" });
        Quote("d");
        Check(sent.Count == 6 && labels.Contains("Terms changed") && !market.Review, "reject refreshes terms, no silent retry");
        Time.realtimeSinceStartupAsDouble += .5;
        Frame("market:item:fish2"); Frame("market:trade");
        Check(sent.Count == 7 && (string)sent.Last()["item"] == "fish2" && (long)sent.Last()["n"] == 1, "fast one-species sale");
        game.Station.RecoveryRequired = true;
        Frame(); Frame("market:trade");
        Check(sent.Count == 7 && !ids.Contains("market:trade"), "unknown outcome blocks trading");
        game = new Game();
        Frame(); Quote("e");
        Check(sent.Count == 8 && market.Receipt == null && !market.Selling, "fresh session drops prior receipt and selection");
        GUILayout.Input = "0";
        Frame(); GUILayout.Input = null;
        Frame("market:trade");
        Check(sent.Count == 8 && !ids.Contains("market:trade"), "zero quantity disabled");
        Frame("market:max"); Frame("market:trade");
        Check(market.Review, "large share of balance requires confirmation");
        profile["credits"] = 64;
        Frame("market:confirm");
        Check(sent.Count == 9 && !market.Review && !game.Station.PendingTrade, "changed balance invalidates review");
        Time.realtimeSinceStartupAsDouble += .5;
        Quote("f");
        Frame("market:buy"); Frame("market:trade");
        Check(market.Review, "one unit consuming half of balance requires review");
        CancelMarketReview();
        Frame();
        Time.realtimeSinceStartupAsDouble += .5;
        Frame();
        // A mouse-down on a price cannot settle after the server replaces its quote,
        // even when both quotes happen to show the same price.
        void Pointer(EventType kind)
        {
            Event.current.type = kind;
            GUILayout.PointerCaption = "Review · Buy 1 × Ferrite   ·   32 cr";
            draw = HubMarket;
            OnGUI();
            GUILayout.PointerCaption = null;
        }
        Pointer(EventType.MouseDown);
        Check(market.Pressed != null, "mouse-down captures painted ticket");
        Frame("market:refresh"); Quote("g");
        Pointer(EventType.MouseUp); Frame();
        Check(!market.Review && sent.Count == 10, "held pointer cannot carry to fresh quote");
        Pointer(EventType.MouseDown); Pointer(EventType.MouseUp); Frame();
        Check(market.Review, "ordinary mouse click still invokes review");
        Frame("market:back");
        Check(!market.Review, "review Back returns to board");
        CompareMarket();
        Check(tab == 4 && market == null && moreFilters && bookItem == "ferrite" && exchangeView == "browse", "comparison visits matching Exchange side and item");
        SetTab(3);
        marketOpen = true;
        Frame();
        game.Station.TradeSequence = 1;
        Quote("h", last: receipt);
        Frame("market:sell"); Frame("market:allfish"); Frame("market:trade");
        Time.realtimeSinceStartupAsDouble++;
        ((JArray)Catalog["FISH_KEYS"]).Add("fish3");
        profile["vault"]["fish3"] = 1;
        Frame("market:confirm");
        Check(!market.Review && market.Waiting == "quote" && !game.Station.PendingTrade,
            "a newly arrived fish species invalidates review even when previous stock is unchanged");
        ((JArray)Catalog["FISH_KEYS"]).RemoveAt(2);
        profile["vault"]["fish3"] = 0;
        Quote("i", last: receipt);
        Check(labels.Any(l => l.Contains("Bought 11 × Ferrite")), "reopen restores last known receipt");
        Frame("market:vault");
        Check(!marketOpen && tab == 3 && vaultSelected == "ferrite", "receipt opens the vault for the traded material");
        CheckLegacyFish();
    }
}
static class NativeItemIcons { public static void Draw(Rect rect, string key) { } }
static class NativeFishIcons { public static void Draw(Rect rect, string item) { } }
static class Time { public static double realtimeSinceStartupAsDouble; }
