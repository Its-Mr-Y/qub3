using System;
using System.Collections.Generic;

// Only IMGUI calls and the unrelated service/page dependencies are stubbed.
partial class Probe
{
    static void Main() => new Probe().Run();
    int checks;
    void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
        checks++;
    }

    void Run()
    {
        int actions = 0;
        Action craft = () => { if (Control("craft", true)) actions++; };
        foreach (bool missing in new[] { true, false })
        {
            actions = 0;
            activate = "craft";
            game.Station.PendingRequest = !missing;
            Layout(missing ? () => { } : craft);
            game.Station.PendingRequest = false;
            Layout(craft);
            Check(actions == 0, "no replay when a removed or disabled action returns");
        }
        actions = 0;
        activate = "craft";
        Layout(craft);
        Layout(craft);
        Check(actions == 1, "one eligible press fires exactly once");

        focusedId = "craft";
        focus = 1;
        game.Station.PendingRequest = true;
        Paint(() => { Control("back"); craft(); Control("next"); });
        game.Station.PendingRequest = false;
        Paint(() => { Control("back"); craft(); Control("next"); });
        Check(focusedId == "craft" && actions == 1, "pending action holds focus without retrying");
        game.Station.RecoveryRequired = true;
        activate = "craft";
        Layout(craft);
        Paint(() => { Control("back"); craft(); });
        game.Station.RecoveryRequired = false;
        Layout(craft);
        Check(focusedId == "back" && actions == 1, "recovery disables actions without replay");

        focus = 1;
        focusedId = "slot";
        Paint(() => { Control("back"); Control("slot"); Control("next"); });
        Paint(() => { Control("back"); Control("new"); Control("slot"); Control("next"); });
        Check(ids[focus + 1] == "next", "D-pad moves from the relocated control");
        focus = 2;
        Paint(() => { Control("back"); Control("new"); Control("salvage", true); });
        Check(focusedId == "new", "removed control cannot leave focus on a different transaction");
        Paint(() => { });
        Check(focusedId == null, "empty repaint clears focus");

        var options = new List<KeyValuePair<string, string>> { new("rig", "Rig") };
        string picked = null;
        Action slot = () =>
        {
            Select("slot", "Tool", options, key => picked = key, 200, true);
            Control("browse");
        };
        openSelect = "slot";
        focus = 1;
        activate = focusedId = "slot:rig";
        Layout(slot);
        Layout(slot);
        Paint(slot);
        Check(picked == "rig" && focusedId == "slot" && openSelect == null, "option returns to owner");
        options.Clear();
        openSelect = "slot";
        Paint(slot);
        Check(!ids.Contains("slot") && openSelect == null, "empty dropdown does not trap Back");

        openSelect = "slot";
        activate = "craft";
        lastGridClickKey = "g:old";
        scroll.y = 540;
        SetTab(4);
        SetTab(2);
        Paint(() => { Control("back"); WorkshopTab("equip", "Equip", true, 2, 80, null); });
        Check(activate == null && openSelect == null && lastGridClickKey == null, "switch drops stale input");
        Check(scroll.y == 0 && focusedId == "equip", "active workshop tab, not back, owns focus");
        workshopTab = 1;
        openSelect = "slot";
        scroll.y = 500;
        BrowseRecipes("tools");
        Check(workshopTab == 0 && craftCategory == "tools" && focusedId == "workshop:category:tools"
            && openSelect == null && scroll.y == 0, "Equip opens the correct crafting category at the top");
        SetTab(4);
        activate = focusedId = "side";
        Layout(() => ExchangeViewButton("side", "Sell", "sell", 100));
        Layout(() => { });
        Check(focusedId == "view:sell", "Exchange stays on the selected side when IDs swap");

        scroll.y = 400;
        focusedId = "offer42";
        OpenOrderEditor("sell", "scrap", null);
        Check(item == "" && scroll.y == 0 && focusedId == "postside", "empty vault focuses editor, not old listing");

        contentHeight = 1000;
        revealFocus = true;
        focusedId = "slot";
        Paint(() => Control("slot", y: 620));
        Check(scroll.y == 468, "reveal bottom edge with padding in content units");
        scroll.y = 120;
        Paint(() => Control("slot", y: 620));
        Check(scroll.y == 120, "allow free manual scroll");
        Paint(() => Control("slot", y: 50));
        Check(scroll.y == 42, "data reflow brings moved target back into view");
        viewportRect.height = 100;
        Paint(() => Control("slot", y: 740));
        Check(scroll.y == 688, "reveal after viewport shrinks");
        MarketChecks();
        Console.WriteLine($"PASS {checks} station navigation checks (stub IMGUI events)");
    }

    Action draw;
    void Layout(Action controls) { Event.current.type = EventType.Layout; draw = controls; OnGUI(); }
    void Paint(Action controls) { Event.current.type = EventType.Repaint; draw = controls; OnGUI(); }
    void DrawStation()
    {
        if (Event.current.type == EventType.Layout)
        {
            var changes = deferred.ToArray();
            deferred.Clear();
            foreach (var change in changes) change();
        }
        DrawScreen(1);
    }
    bool Control(string id, bool action = false, float y = 20)
    {
        GUILayoutUtility.rect = new Rect(0, y, 100, 40);
        return Button(id, id, option, true, action);
    }

    readonly List<Action> deferred = new();
    void Defer(Action change) => deferred.Add(change);
    void Gap(float n) { }
    void RefreshBook(int n) { }
    void SetExchangeView(string view) => exchangeView = view;
    List<KeyValuePair<string, string>> ItemOptions(bool sell) => new();
    public string item, quantity, price, postSide, craftCategory;
    public int workshopTab;
    void Outline(Rect r, int color, int w, int radius) { }
    class View { public bool CanSell => true; public bool Issued => false; public void Hide() { } public void Close() { } }
    View collectionPreview = new(), fishBuyer = new(), finishInventory = new(), liveryShowroom = new();
    public int focus, tab, sortIndex;
    public string openSelect, focusedId, activate, reveal, comparedHullId, exchangeView, bookSide, filter, bookCategory, bookItem, lastGridClickKey;
    public bool padFocus = true, inScroll = true, revealFocus, pinnedView, marketOpen, editorOpen, collectionDragging,
        pendingBookRefresh, textFocused, clearTextFocus, mine, moreFilters;
    public double searchRefreshAt;
    float contentWidth = 400, contentHeight;
    Rect scrollViewport, collectionImageBounds, viewportRect = new(0, 180, 400, 200);
    Vector2 scroll;
    List<string> ids = new(), frameIds = new();
    HashSet<string> frameActions = new();
    Dictionary<string, Rect> buttonRects = new();
    Dictionary<GUIStyle, float> heights = new();
    GUIStyle option = new(), select = new(), tabOn = new(), tabStyle = new(), segOn = new();

    Game game = new();
}

enum EventType { Layout, Repaint, MouseDown, MouseUp, Used }
class Event { public static Event current = new(); public EventType type; }
struct Vector2 { public float y; public static Vector2 zero => default; }
struct Rect
{
    public float x, y, width, height;
    public float xMax => x + width;
    public Rect(float x, float y, float w, float h) { this.x = x; this.y = y; width = w; height = h; }
}
class GUIStyle { }
class GUILayoutOption { }
static class GUI
{
    public static bool enabled = true;
    public static void Label(Rect rect, string label, GUIStyle style) { }
    public static void SetNextControlName(string name) { }
}
struct Color { }
static class NativeUiTheme
{
    public const int Accent = 1;
    public static Color Ink = new();
    public static Color RemapLegacy(string color, Color fallback) => fallback;
    public static Color InputBg = new(), Border = new(), Surface = new(), Secondary = new(),
        Gold = new(), InkDim = new(), Backdrop = new();
}
static class NativeFonts { public static GUIStyle ForText(GUIStyle style, string text) => style; }
static class GUILayoutUtility
{
    public static Rect rect;
    public static Rect GetLastRect() => rect;
    public static Rect GetRect(int w, int h, params GUILayoutOption[] options) => rect;
}
static class GUILayout
{
    public static GUILayoutOption Width(float w) => null;
    public static GUILayoutOption MinHeight(float h) => null;
    public static string PointerCaption;
    public static bool Button(string text, GUIStyle style, GUILayoutOption[] opts)
    {
        if (!GUI.enabled || PointerCaption != text) return false;
        if (Event.current.type == EventType.MouseDown) Event.current.type = EventType.Used;
        return Event.current.type == EventType.MouseUp;
    }
    public static string Input;
    public static string TextField(string text, int limit, GUIStyle style, params GUILayoutOption[] options) => Input ?? text;
    public static GUILayoutOption Height(float h) => null;
    public static void FlexibleSpace() { }
    public static void BeginVertical() { }
    public static void BeginVertical(GUIStyle style, params GUILayoutOption[] options) { }
    public static void BeginHorizontal(GUIStyle style) { }
    public static void EndHorizontal() { }
    public static void BeginVertical(GUILayoutOption width) { }
    public static void EndVertical() { }
    public static void EndScrollView() { }
    public static void EndArea() { }
}
