using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Native presentation of existing Node services. All buttons send requests; no local grants/debits.
    public sealed class StationUI : MonoBehaviour
    {
        public static JObject Catalog { get; private set; }
        public bool Open { get; private set; }
        public string Page => pages[tab];
        public bool BuySide => buySide;
        static readonly string[] pages =
        {
            "Flight deck",
            "Hangar",
            "Workshop",
            "Vault",
            "Exchange",
            "Journey",
        };
        NativeApp app;
        CreatureCollectionPreview collectionPreview;
        public CreatureCollectionPreview CollectionPreview => collectionPreview;
        Game game;
        JObject profile;
        int shownRevision = -1;
        readonly Dictionary<string, float> buttonY = new Dictionary<string, float>();
        bool inScroll;
        string reveal;
        Rect collectionImageBounds;
        public bool CollectionPreviewVisible =>
            collectionImageBounds.height > 0
            && collectionImageBounds.y >= scrollViewport.y + 8 - 2
            && collectionImageBounds.yMax <= scrollViewport.yMax - 8 + 2;
        Rect panelBounds,
            scrollViewport;
        Vector2 scroll;
        string filter = "",
            quantity = "1",
            price = "1",
            item = "scrap";
        bool buySide,
            mine;
        int tab,
            focus,
            bookPage;
        string activate,
            focusedId;
        readonly List<string> ids = new List<string>();
        readonly List<string> frameIds = new List<string>();
        GUIStyle title,
            text,
            small,
            button,
            field;
        public string CatalogHash => (string)Catalog["hash"];

        public static int Level(long xp)
        {
            var thresholds = (JArray)Catalog["XP_AT"];
            int level = 1;
            while (level + 1 < thresholds.Count && xp >= (long)thresholds[level + 1])
                level++;
            return level;
        }

        void Awake()
        {
            app = GetComponent<NativeApp>();
            collectionPreview = gameObject.AddComponent<CreatureCollectionPreview>();
            Catalog = JObject.Parse(Resources.Load<TextAsset>("service-catalog").text);
        }

        public void ShowPage(int page)
        {
            if (app.StationInputBlocked || app.CurrentGame?.Docked != true || !app.CurrentGame.Station.Supported)
                return;
            Open = true;
            SetTab(Math.Max(0, Math.Min(pages.Length - 1, page)));
        }

        void SetTab(int value)
        {
            if (tab == 5 && value != 5)
                collectionPreview.Hide();
            tab = value;
            scroll = Vector2.zero;
            focus = 0;
            focusedId = null;
            ids.Clear();
            frameIds.Clear();
            activate = null;
            buttonY.Clear();
            reveal = null;
            collectionImageBounds = default;
            if (tab == 4)
                RefreshBook(0);
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Uses the very same semantic button path as D-pad/A activation in OnGUI, never calls a service directly.
        public bool ActivateForSmoke(string id)
        {
            if (app.StationInputBlocked || !Open || !ids.Contains(id))
                return false;
            focus = ids.IndexOf(id);
            focusedId = id;
            activate = id;
            KeepFocusedVisible();
            return true;
        }
#endif

        public void Close()
        {
            collectionPreview.Hide();
            Open = false;
            activate = null;
        }

        void OnDestroy()
        {
            if (collectionPreview)
                collectionPreview.Hide();
        }

        void Update()
        {
            game = app.CurrentGame;
            if (game?.Docked != true || !game.Station.Supported)
            {
                Close();
                return;
            }
            if (app.StationInputBlocked)
            {
                Close();
                return;
            }
            var k = Keyboard.current;
            var pad = Gamepad.current;
            if (
                (k?.fKey.wasPressedThisFrame ?? false)
                || (!Open && (pad?.buttonNorth.wasPressedThisFrame ?? false))
            )
            {
                if (Open)
                    Close();
                else
                    ShowPage(0);
            }
            if (!Open || (!Application.isFocused && !app.SmokeMode))
                return;
            if (
                (k?.escapeKey.wasPressedThisFrame ?? false)
                || (pad?.buttonEast.wasPressedThisFrame ?? false)
            )
            {
                Close();
                return;
            }
            if (pad != null)
            {
                if (pad.leftShoulder.wasPressedThisFrame)
                    SetTab((tab + pages.Length - 1) % pages.Length);
                if (pad.rightShoulder.wasPressedThisFrame)
                    SetTab((tab + 1) % pages.Length);
                int delta =
                    (pad.dpad.down.wasPressedThisFrame ? 1 : 0)
                    - (pad.dpad.up.wasPressedThisFrame ? 1 : 0);
                if (delta != 0 && ids.Count > 0)
                {
                    focus = (focus + delta + ids.Count) % ids.Count;
                    focusedId = ids[focus];
                    KeepFocusedVisible();
                }
                if (pad.buttonSouth.wasPressedThisFrame && focusedId != null)
                    activate = focusedId;
                scroll.y = Math.Max(
                    0,
                    scroll.y - pad.rightStick.ReadValue().y * Time.unscaledDeltaTime * 600
                );
            }
        }

        // Used by physical controller navigation and development acceptance alike.
        void KeepFocusedVisible()
        {
            if (focusedId != null && buttonY.TryGetValue(focusedId, out float y))
                KeepVisible(y, 31);
        }

        void KeepVisible(float y, float height)
        {
            if (scrollViewport.height <= 16)
                return;
            float top = scrollViewport.y + 8,
                bottom = scrollViewport.yMax - 8;
            if (y < top)
                scroll.y = Math.Max(0, scroll.y - (top - y));
            else if (y + height > bottom)
                scroll.y += y + height - bottom;
        }

        bool Send(JObject request) =>
            game?.Service(request, Time.realtimeSinceStartupAsDouble) == true;

        bool Act(string op, params object[] args)
        {
            var request = new JObject { ["t"] = op };
            for (int i = 0; i < args.Length; i += 2)
                request[(string)args[i]] =
                    args[i + 1] == null ? JValue.CreateNull() : JToken.FromObject(args[i + 1]);
            return Send(request);
        }

        public bool RefreshBook(int page)
        {
            bookPage = Math.Max(0, page);
            return Act(
                "postBook",
                "side",
                buySide ? "buy" : "sell",
                "item",
                "",
                "mine",
                mine,
                "search",
                filter,
                "sort",
                "best",
                "category",
                "",
                "page",
                bookPage
            );
        }

        bool Click(string id, string caption, bool allowed = true, float width = 0)
        {
            bool old = GUI.enabled;
            bool ready = allowed && !game.Station.PendingRequest && !game.Station.PendingTrade;
            GUI.enabled = old && ready;
            if (ready && Event.current.type == EventType.Repaint)
                frameIds.Add(id);
            bool active = id == focusedId;
            Color color = GUI.color;
            if (active)
                GUI.color = new Color(.3f, 1, .85f);
            bool mouse =
                width > 0
                    ? GUILayout.Button(
                        caption,
                        NativeFonts.ForText(button, caption),
                        GUILayout.Width(width)
                    )
                    : GUILayout.Button(caption, NativeFonts.ForText(button, caption));
            bool pad = activate == id && Event.current.type == EventType.Layout && ready;
            if (pad)
                activate = null;
            if (inScroll && Event.current.type == EventType.Repaint)
                buttonY[id] = GUIUtility
                    .GUIToScreenPoint(GUILayoutUtility.GetLastRect().position)
                    .y;
            GUI.color = color;
            GUI.enabled = old;
            return mouse || pad;
        }

        bool Navigation(string id, string caption, float width)
        {
            // Navigation remains available while a transaction is pending.
            bool old = GUI.enabled;
            GUI.enabled = true;
            if (Event.current.type == EventType.Repaint)
                frameIds.Add(id);
            var oldColor = GUI.color;
            if (id == focusedId)
                GUI.color = Color.cyan;
            bool hit = GUILayout.Button(
                caption,
                NativeFonts.ForText(button, caption),
                GUILayout.Width(width)
            );
            if (activate == id && Event.current.type == EventType.Layout)
            {
                activate = null;
                hit = true;
            }
            if (inScroll && Event.current.type == EventType.Repaint)
                buttonY[id] = GUIUtility
                    .GUIToScreenPoint(GUILayoutUtility.GetLastRect().position)
                    .y;
            GUI.color = oldColor;
            GUI.enabled = old;
            return hit;
        }

        void Label(string value, bool heading = false) =>
            GUILayout.Label(value, NativeFonts.ForText(heading ? title : text, value));

        static long Number(JToken token) => (long?)token ?? 0;

        static string Name(string key)
        {
            return (string)Catalog["NAMES2"][key]
                ?? (string)Catalog["CRAFT"][key]?["name"]
                ?? (string)Catalog["FINISHES"][key]?["name"]
                ?? (string)Catalog["TRAILS"][key]?["name"]
                ?? key;
        }

        static bool Has(JToken array, JToken key) =>
            array is JArray a && a.Any(v => JToken.DeepEquals(v, key));

        long Vault(string key) => Number(profile["vault"]?[key]);

        bool Matches(string key, string name) =>
            string.IsNullOrEmpty(filter)
            || (key + " " + name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;

        bool Units(out int n) =>
            int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out n)
            && n > 0
            && n <= 10000;

        void RowStart() => GUILayout.BeginHorizontal();

        void RowEnd() => GUILayout.EndHorizontal();

        void OnGUI()
        {
            if (!Open || game?.Docked != true || !game.Station.Supported
                || app.StationInputBlocked)
                return;
            if (shownRevision != game.Station.Revision || profile == null)
            {
                profile = game.Station.Profile;
                shownRevision = game.Station.Revision;
            }
            if (profile == null)
                return;
            if (text == null)
            {
                text = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
                NativeFonts.Apply(text, NativeFonts.Face.ChakraRegular);
                field = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.textField) { fontSize = 15 },
                    NativeFonts.Face.ChakraRegular
                );
                text.normal.textColor = new Color(.84f, .94f, .95f);
                small = new GUIStyle(text) { fontSize = 12 };
                title = NativeFonts.Apply(
                    new GUIStyle(text) { fontSize = 23 },
                    NativeFonts.Face.OxaniumExtraBold
                );
                button = NativeFonts.Apply(
                    new GUIStyle(GUI.skin.button) { fontSize = 14, fixedHeight = 31 },
                    NativeFonts.Face.ChakraSemiBold
                );
            }
            if (Event.current.type == EventType.Repaint)
                frameIds.Clear();
            float w = Math.Min(Screen.width - 40, 1120),
                h = Math.Max(300, Screen.height - 60);
            var area = new Rect((Screen.width - w) * .5f, 25, w, h);
            panelBounds = area;
            GUI.color = new Color(.015f, .04f, .06f, .99f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUILayout.BeginArea(new Rect(area.x + 18, area.y + 14, w - 36, h - 28));
            Label(
                "HUB COMMONS  /  "
                    + Page.ToUpperInvariant()
                    + "     "
                    + Number(profile["credits"]).ToString("N0")
                    + " cr",
                true
            );
            GUILayout.Label(
                "SERVER-CONFIRMED DOCK · Cargo unload and hull repair are automatic. F / B closes · pad LB/RB tabs, D-pad/A actions, right stick scroll.",
                NativeFonts.ForText(
                    small,
                    "SERVER-CONFIRMED DOCK · Cargo unload and hull repair are automatic. F / B closes · pad LB/RB tabs, D-pad/A actions, right stick scroll."
                )
            );
            RowStart();
            for (int i = 0; i < pages.Length; i++)
                if (Navigation("tab" + i, (tab == i ? "• " : "") + pages[i], (w - 125) / 7))
                    SetTab(i);
            if (Navigation("close", "Close", 70))
                Close();
            RowEnd();
            if (tab != 0 && tab != 5)
            {
                RowStart();
                Label("Search");
                filter = GUILayout.TextField(
                    filter,
                    NativeFonts.ForText(field, filter),
                    GUILayout.Width(220)
                );
                Label("Quantity");
                quantity = GUILayout.TextField(
                    quantity,
                    NativeFonts.ForText(field, quantity),
                    GUILayout.Width(80)
                );
                RowEnd();
            }
            scroll = GUILayout.BeginScrollView(scroll);
            inScroll = true;
            switch (tab)
            {
                case 0:
                    Deck();
                    break;
                case 1:
                    Hangar();
                    break;
                case 2:
                    Workshop();
                    break;
                case 3:
                    VaultPage();
                    break;
                case 4:
                    Exchange();
                    break;
                case 5:
                    Journey();
                    break;
            }
            inScroll = false;
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                var viewport = GUILayoutUtility.GetLastRect();
                scrollViewport = new Rect(
                    GUIUtility.GUIToScreenPoint(viewport.position),
                    viewport.size
                );
            }
            // Accepted station notes own the source slot. Server service diagnostics
            // remain the fallback; a big warning must not duplicate generic status.
            string stationNotice = app.CurrentStationNotice ?? game.Station.Note;
            GUILayout.Label(stationNotice, NativeFonts.ForText(text, stationNotice));
            if (game.Station.PendingRequest || game.Station.PendingTrade)
                GUILayout.Label(
                    "Waiting for authoritative response — requests are never automatically retried.",
                    NativeFonts.ForText(
                        small,
                        "Waiting for authoritative response — requests are never automatically retried."
                    )
                );
            GUILayout.EndArea();
            if (Event.current.type == EventType.Repaint)
            {
                if (reveal == "collection:preview" && collectionImageBounds.height > 0)
                {
                    KeepVisible(collectionImageBounds.y, collectionImageBounds.height);
                    reveal = null;
                }
                ids.Clear();
                ids.AddRange(frameIds);
                if (ids.Count > 0 && !ids.Contains(focusedId))
                {
                    focus = Math.Min(focus, ids.Count - 1);
                    focusedId = ids[focus];
                }
            }
        }

        void Deck()
        {
            Label("Flight deck", true);
            Label(
                "Pilot "
                    + game.Callsign
                    + " · "
                    + Name((string)profile["lo"]?["hull"])
                    + " · Hull "
                    + game.Hp
                    + " / Shield "
                    + game.Shield
            );
            Label(
                "Hold: "
                    + Number(profile["used"])
                    + " / "
                    + Number(profile["cap"])
                    + " units · N retracts gear and lifts off (close services first)."
            );
            var receipt = game.Station.Receipt;
            if (receipt != null)
            {
                Label("Dock receipt", true);
                foreach (var e in ((JObject)receipt["items"]).Properties())
                    Label(e.Value + " × " + Name(e.Name) + " → vault");
                Label("+" + receipt["xp"] + " Hauling XP");
            }
            else
                Label(
                    "No cargo receipt for this docking. The server unloads any cargo on contact."
                );
            foreach (
                var entry in ((JObject)profile["cargo"])
                    .Properties()
                    .Where(p => Number(p.Value) > 0)
            )
                Label("Hold: " + entry.Value + " × " + Name(entry.Name));
            Label("Station services", true);
            Label(
                "Hangar: owned hulls, loadout, cosmetics and upgrades. Workshop: refine, craft and fit. Vault: inventory, fish and bait. Exchange: player orders and escrow. Journey: skills, projects and collection."
            );
            if (profile["lastRimLoss"] is JObject loss)
                Label("Last Black Rim loss: " + loss.ToString(Newtonsoft.Json.Formatting.None));
        }

        void ChangeLo(string key, JToken value)
        {
            var lo = (JObject)profile["lo"].DeepClone();
            lo[key] = value.DeepClone();
            Act("lo", "lo", lo);
        }

        void Hangar()
        {
            var lo = (JObject)profile["lo"];
            Label("Fleet", true);
            foreach (var entry in ((JObject)Catalog["HULLS"]).Properties())
            {
                var hull = entry.Name;
                var def = entry.Value;
                if (!Matches(hull, (string)def["name"]))
                    continue;
                bool owned = Has(profile["owned"]?["hull"], hull);
                RowStart();
                Label(
                    def["name"]
                        + " · "
                        + def["hp"]
                        + " hull · "
                        + def["spd"]
                        + " m/s · "
                        + def["blurb"]
                );
                if (owned)
                {
                    if (
                        Click(
                            "hull:" + hull,
                            (string)lo["hull"] == hull ? "Equipped" : "Equip",
                            (string)lo["hull"] != hull,
                            130
                        )
                    )
                        ChangeLo("hull", hull);
                }
                else if (!(bool?)profile["picked"] == true && Has(Catalog["STARTERS"], hull))
                {
                    if (Click("starter:" + hull, "Choose starter", true, 130))
                        Act("starter", "hull", hull);
                }
                else
                {
                    long cost = Number(Catalog["PRICES"]["hull"][hull]);
                    if (
                        Click(
                            "buyhull:" + hull,
                            "Buy " + cost + " cr",
                            Number(profile["credits"]) >= cost,
                            130
                        )
                    )
                        Act("buy", "cat", "hull", "key", hull);
                }
                RowEnd();
            }
            foreach (var category in new[] { "wep", "shd" })
            {
                Label(category == "wep" ? "Weapons" : "Shields", true);
                var defs = (JObject)Catalog[category == "wep" ? "WEAPONS" : "SHIELDS"];
                foreach (var e in ((JObject)Catalog["PRICES"][category]).Properties())
                {
                    bool owned = Has(profile["owned"]?[category], e.Name);
                    var def = defs[e.Name];
                    if (!Matches(e.Name, (string)def?["name"]))
                        continue;
                    RowStart();
                    Label((string)def?["name"] ?? e.Name);
                    if (owned)
                    {
                        if (Click(category + e.Name, "Equip primary", true, 140))
                            ChangeLo(category, e.Name);
                        if (
                            category == "wep"
                            && Click("secondary" + e.Name, "Equip secondary", true, 150)
                        )
                            ChangeLo("wep2", e.Name);
                    }
                    else if (
                        Click(
                            "buy" + category + e.Name,
                            "Buy " + e.Value + " cr",
                            Number(profile["credits"]) >= Number(e.Value),
                            150
                        )
                    )
                        Act("buy", "cat", category, "key", e.Name);
                    RowEnd();
                }
            }
            Label("Paint / trim / landing gear", true);
            if (Click("factorygear", "Factory landing gear"))
                ChangeLo("gearPaint", -1);
            var paints = (JArray)Catalog["PAINTS"];
            for (int i = 0; i < paints.Count; i++)
            {
                string finish = ((JObject)Catalog["FINISHES"])
                    .Properties()
                    .FirstOrDefault(p => (int?)p.Value["index"] == i)
                    ?.Name;
                if (finish != null && !Has(profile["finishes"], finish))
                    continue;
                string name = (string)paints[i][0];
                if (!Matches("paint" + i, name))
                    continue;
                RowStart();
                Label(name);
                foreach (string slot in new[] { "paint", "trim", "gearPaint" })
                    if (Click(slot + i, slot + ((int?)lo[slot] == i ? " ✓" : ""), true, 130))
                        ChangeLo(slot, i);
                RowEnd();
            }
            Label("Engine colors", true);
            for (int i = 0; i < ((JArray)Catalog["ENGINES"]).Count; i++)
                if (
                    Click(
                        "engine" + i,
                        (string)Catalog["ENGINES"][i][0],
                        Catalog["ENGINES"][i].Count() < 3
                            || Has(profile["finishes"], Catalog["ENGINES"][i][2])
                    )
                )
                    ChangeLo("eng", i);
            Label("Garden skins", true);
            if (Click("noskin", "Default skin"))
                ChangeLo("skin", "");
            foreach (var skin in (JArray)Catalog["SKINS"])
                if (Click("skin" + skin, skin.ToString(), Has(profile["cosmetics"], skin)))
                    ChangeLo("skin", skin);
            Label("Trails", true);
            if (Click("notrail", "No trail"))
                ChangeLo("trail", "");
            foreach (var trail in (JArray)profile["owned"]["trails"])
                if (Click("trail" + trail, Name((string)trail)))
                    ChangeLo("trail", trail);
            Label("Fleet liveries", true);
            if (Click("liverydefault", "Default livery"))
                Act("equipLivery", "id", "");
            foreach (JObject livery in game.Station.Liveries ?? new JArray())
            {
                string id = (string)livery["id"];
                if (
                    game.Station.AccountLiveries?.Any(v => (string)v["id"] == id) == true
                    || Has(profile["skillLiveries"], id)
                )
                    if (
                        Click(
                            "livery" + id,
                            ((string)livery["name"] ?? id)
                                + (game.Station.EquippedLivery == id ? " ✓" : "")
                        )
                    )
                        Act("equipLivery", "id", id);
            }
            Label("Upgrades (not active in ranked/practice)", true);
            foreach (var up in ((JObject)Catalog["UPGRADES"]).Properties())
            {
                int level = (int?)profile["up"]?[up.Name] ?? 0;
                RowStart();
                Label(
                    up.Value["name"]
                        + " "
                        + level
                        + "/"
                        + Catalog["UP_MAX"]
                        + " · "
                        + up.Value["blurb"]
                );
                if (level < (int)Catalog["UP_MAX"])
                {
                    long cost = Number(Catalog["upCosts"][level]);
                    if (
                        Click(
                            "up" + up.Name,
                            "Upgrade " + cost + " cr",
                            Number(profile["credits"]) >= cost,
                            180
                        )
                    )
                        Act("upgrade", "k", up.Name);
                }
                RowEnd();
            }
        }

        void Workshop()
        {
            Label("Refinery", true);
            foreach (var e in ((JObject)Catalog["REFINE"]).Properties())
            {
                var def = e.Value;
                RowStart();
                Label(
                    Name(e.Name)
                        + " · "
                        + def["n"]
                        + " × "
                        + Name((string)def["from"])
                        + " per unit · +"
                        + def["xp"]
                        + " Engineering XP"
                );
                if (
                    Click(
                        "refine" + e.Name,
                        "Refine",
                        Units(out var n) && Vault((string)def["from"]) >= Number(def["n"]),
                        120
                    )
                )
                    Act("refine", "r", e.Name, "n", n);
                RowEnd();
            }
            Label(
                "Crafting · Engineering " + Level(Number(profile["skills"]?["engineering"])),
                true
            );
            foreach (var kind in new[] { "CRAFT", "TRAIL_RECIPES" })
            foreach (var e in ((JObject)Catalog[kind]).Properties())
            {
                var def = e.Value;
                if (!Matches(e.Name, (string)def["name"]))
                    continue;
                bool can = Level(Number(profile["skills"]?["engineering"])) >= Number(def["eng"]);
                var costs = (JObject)def["cost"];
                RowStart();
                Label(
                    def["name"]
                        + " · Engineering "
                        + def["eng"]
                        + " · "
                        + string.Join(
                            ", ",
                            costs.Properties().Select(p => p.Value + " " + Name(p.Name))
                        )
                        + "\n"
                        + def["blurb"]
                );
                can &= costs.Properties().All(p => Vault(p.Name) >= Number(p.Value));
                if (Click("craft" + e.Name, "Craft", can, 110))
                    Act("craft", "item", e.Name);
                RowEnd();
            }
            Label("Equipment", true);
            foreach (string slot in ((JArray)Catalog["FIT_SLOTS"]).Values<string>())
            {
                string current = (string)profile["fit"]?[slot];
                RowStart();
                Label(slot + " · " + (current == null ? "empty" : Name(current)));
                if (Click("unfit" + slot, "Unequip", current != null, 120))
                    Act("fit", "slot", slot, "item", null);
                RowEnd();
                foreach (var e in ((JObject)Catalog["CRAFT"]).Properties())
                {
                    string itemSlot = (string)e.Value["slot"];
                    bool compatible =
                        itemSlot == slot
                        || (itemSlot == "gun" && (slot == "gun1" || slot == "gun2"));
                    if (compatible && Vault(e.Name) > 0 && Matches(e.Name, (string)e.Value["name"]))
                        if (
                            Click(
                                "fit" + slot + e.Name,
                                "Fit " + Name(e.Name) + " ×" + Vault(e.Name)
                            )
                        )
                            Act("fit", "slot", slot, "item", e.Name);
                }
            }
            Label("Hull mounts", true);
            string hull = (string)profile["lo"]["hull"];
            var layout = profile["mounts"]?[hull] ?? Catalog["DEFAULT_MOUNT"];
            foreach (string hold in new[] { "center", "racks" })
            foreach (string winch in new[] { "center", "port", "starboard" })
                if (
                    Click(
                        "mount" + hold + winch,
                        "Hold "
                            + hold
                            + " · Winch "
                            + winch
                            + (
                                ((string)layout["hold"] == hold && (string)layout["winch"] == winch)
                                    ? " ✓"
                                    : ""
                            )
                    )
                )
                    Act("mount", "hull", hull, "hold", hold, "winch", winch);
        }

        void VaultPage()
        {
            Label("Vault", true);
            if (Click("sellall", "Sell all fish at station prices"))
                Act("sell", "k", "all");
            foreach (
                var e in ((JObject)profile["vault"]).Properties().Where(p => Number(p.Value) > 0)
            )
            {
                if (!Matches(e.Name, Name(e.Name)))
                    continue;
                RowStart();
                Label(e.Value + " × " + Name(e.Name));
                if (Has(Catalog["FISH_KEYS"], e.Name))
                {
                    if (
                        Click(
                            "sell" + e.Name,
                            "Sell · " + Catalog["fishPrices"][e.Name] + " cr each",
                            Units(out var n),
                            200
                        )
                    )
                        Act("sell", "k", e.Name, "n", n);
                }
                if (
                    Catalog["PAINT_CASES"][e.Name] != null
                    && Click("identify" + e.Name, "Identify", true, 130)
                )
                    Act("workshopItem", "action", "identify", "item", e.Name);
                if (
                    (Catalog["FINISHES"][e.Name] != null || e.Name == "hunterGlow")
                    && Click(
                        "unlock" + e.Name,
                        "Unlock finish",
                        !Has(profile["finishes"], e.Name),
                        130
                    )
                )
                    Act("workshopItem", "action", "unlock", "item", e.Name);
                if (
                    e.Name == "wreckLead"
                    && Click("plot", "Plot wreck", (bool?)profile["wreckTrip"] != true, 130)
                )
                    Act("workshopItem", "action", "plot", "item", e.Name);
                if (
                    Catalog["BAITS"][e.Name] != null
                    && Click(
                        "bait" + e.Name,
                        "Load bait",
                        Units(out var bait) && bait <= (int)Catalog["BAIT_CAP"],
                        130
                    )
                )
                    Act("workshopItem", "action", "loadBait", "item", e.Name, "n", bait);
                RowEnd();
            }
            Label(
                "Rig bait: "
                    + (
                        profile["bait"]?.Type == JTokenType.Object
                            ? profile["bait"]["n"] + " × " + Name((string)profile["bait"]["item"])
                            : "none"
                    )
            );
            if (
                Click(
                    "unloadbait",
                    "Unload unused bait",
                    profile["bait"]?.Type == JTokenType.Object
                )
            )
                Act("workshopItem", "action", "unloadBait");
        }

        void Exchange()
        {
            Label("Exchange · server escrow and listing tax", true);
            RowStart();
            if (Navigation("side", buySide ? "Buy orders" : "Sell orders", 150))
            {
                buySide = !buySide;
                RefreshBook(0);
            }
            if (Navigation("mine", mine ? "My orders" : "All pilots", 150))
            {
                mine = !mine;
                RefreshBook(0);
            }
            if (Click("refresh", "Refresh", true, 120))
                RefreshBook(bookPage);
            RowEnd();
            var book = game.Station.Book;
            if (book != null)
            {
                Label("Page " + ((int)book["page"] + 1) + " / " + book["pages"]);
                foreach (JObject order in (JArray)book["rows"])
                {
                    RowStart();
                    Label(
                        order["side"]
                            + " "
                            + order["left"]
                            + " × "
                            + Name((string)order["item"])
                            + " @ "
                            + order["price"]
                            + " cr · expires "
                            + DateTimeOffset
                                .FromUnixTimeMilliseconds((long)order["until"])
                                .ToLocalTime()
                                .ToString("g")
                    );
                    string id = (string)order["id"];
                    if ((bool)order["mine"])
                    {
                        if (Click("cancel" + id, "Cancel order", true, 140))
                            Act("postOrder", "action", "cancel", "id", id);
                    }
                    else if (
                        Click(
                            "fill" + id,
                            "Fill quantity",
                            Units(out var n) && n <= Number(order["left"]),
                            140
                        )
                    )
                        Act("postOrder", "action", "fill", "id", id, "n", n);
                    RowEnd();
                }
                RowStart();
                if (Click("prev", "Previous", (int)book["page"] > 0, 140))
                    RefreshBook((int)book["page"] - 1);
                if (Click("next", "Next", (int)book["page"] + 1 < (int)book["pages"], 140))
                    RefreshBook((int)book["page"] + 1);
                RowEnd();
            }
            Label("Post a seven-day order", true);
            Label(
                "Item: "
                    + Name(item)
                    + " · item picker uses current search. Quantity is above. Unit price 1–1,000,000 cr."
            );
            RowStart();
            price = GUILayout.TextField(
                price,
                NativeFonts.ForText(field, price),
                GUILayout.Width(150)
            );
            bool valid =
                Units(out var count)
                && int.TryParse(
                    price,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var unit
                )
                && unit > 0
                && unit <= 1000000;
            // Listing tax remains server-calculated. UI intentionally does not debit/reserve balances.
            if (Click("postsell", "Post sell order", valid && Vault(item) >= count, 180))
                Act(
                    "postOrder",
                    "action",
                    "post",
                    "side",
                    "sell",
                    "item",
                    item,
                    "n",
                    count,
                    "price",
                    int.Parse(price, CultureInfo.InvariantCulture)
                );
            if (Click("postbuy", "Post buy order", valid, 180))
                Act(
                    "postOrder",
                    "action",
                    "post",
                    "side",
                    "buy",
                    "item",
                    item,
                    "n",
                    count,
                    "price",
                    int.Parse(price, CultureInfo.InvariantCulture)
                );
            RowEnd();
            foreach (string key in ((JArray)Catalog["VAULT_KEYS"]).Values<string>())
                if (
                    Matches(key, Name(key))
                    && Navigation("pick" + key, (key == item ? "✓ " : "") + Name(key), 300)
                )
                    item = key;
        }

        void Journey()
        {
            Label("Skills", true);
            foreach (var e in ((JObject)profile["skills"]).Properties())
            {
                int level = Level(Number(e.Value));
                var xp = (JArray)Catalog["XP_AT"];
                Label(
                    e.Name
                        + " · Level "
                        + level
                        + " · "
                        + e.Value
                        + " XP"
                        + (level + 1 < xp.Count ? " / " + xp[level + 1] + " next" : " · MAX")
                );
            }
            Label("Projects", true);
            var project = profile["project"];
            foreach (var e in ((JObject)Catalog["PROJECTS"]).Properties())
            {
                Label(e.Value["name"] + " · " + e.Value["where"] + " · " + e.Value["risk"]);
                Label((string)e.Value["text"]);
                foreach (var need in ((JObject)e.Value["needs"]).Properties())
                    Label(
                        need.Name
                            + " "
                            + (project?["count"]?[need.Name] ?? new JValue(0))
                            + "/"
                            + need.Value
                    );
                if (
                    Click(
                        "project" + e.Name,
                        (string)project?["selected"] == e.Name ? "Tracking" : "Track project"
                    )
                )
                    Act("project", "key", e.Name);
            }
            foreach (string hull in new[] { "interceptor", "frigate" })
                if (
                    Click(
                        "license" + hull,
                        "Claim " + hull + " license",
                        (bool?)profile["projectRewards"] == true
                            && (bool?)project?["done"] != true
                            && project?["complete"] is JArray done
                            && done.Count > 0
                            && !Has(profile["owned"]?["hull"], hull)
                    )
                )
                    Act("license", "hull", hull);
            Label("Creature collection", true);
            Label(
                "Only server-logged catches reveal their colors. Select a species to inspect its original voxel art."
            );
            if (collectionPreview.SelectedId != null)
            {
                string selected = collectionPreview.SelectedId;
                bool discovered = Number(profile["flog"]?[selected]) > 0;
                collectionPreview.Show(selected, discovered); // Live server revision can reveal a catch.
                var selectedDef = Catalog["FISH"][selected];
                Label(
                    discovered
                        ? (string)selectedDef["n"]
                            + " · "
                            + selectedDef["r"]
                            + " · "
                            + Number(profile["flog"]?[selected])
                            + " logged"
                        : "Undiscovered · silhouette"
                );
                float imageSize =
                    scrollViewport.height > 16
                        ? Mathf.Clamp(scrollViewport.height - 16, 64, 220)
                        : 220;
                var image = GUILayoutUtility.GetRect(
                    imageSize,
                    imageSize,
                    GUILayout.Width(imageSize),
                    GUILayout.Height(imageSize)
                );
                if (
                    Event.current.type == EventType.Repaint
                    && collectionPreview.PreviewTexture != null
                )
                {
                    GUI.DrawTexture(image, collectionPreview.PreviewTexture, ScaleMode.ScaleToFit);
                    collectionImageBounds = new Rect(
                        GUIUtility.GUIToScreenPoint(image.position),
                        image.size
                    );
                }
                RowStart();
                if (Click("collection:orbitLeft", "Rotate left", true, 120))
                    collectionPreview.Rotate(-30);
                if (Click("collection:orbitRight", "Rotate right", true, 120))
                    collectionPreview.Rotate(30);
                RowEnd();
            }
            foreach (string fish in ((JArray)Catalog["FISH_KEYS"]).Values<string>())
            {
                long catches = Number(profile["flog"]?[fish]);
                var def = Catalog["FISH"][fish];
                if (
                    Click(
                        "collection:" + fish,
                        (catches > 0 ? (string)def["n"] : "???")
                            + " · "
                            + catches
                            + " logged"
                            + (catches > 0 ? " · " + def["r"] : ""),
                        true,
                        285
                    )
                )
                {
                    collectionPreview.Show(fish, catches > 0);
                    reveal = "collection:preview";
                }
            }
            Label("Progression", true);
            Label(
                "Rank "
                    + profile["rating"]
                    + " · "
                    + profile["w"]
                    + "W "
                    + profile["l"]
                    + "L "
                    + profile["d"]
                    + "D · "
                    + profile["kills"]
                    + " kills / "
                    + profile["deaths"]
                    + " deaths"
            );
            Label(
                "Ranked 1v1: "
                    + profile["solo"]?["rating"]
                    + " · "
                    + profile["solo"]?["matches"]
                    + " matches"
            );
            Label(
                "Unlocked cosmetics: "
                    + profile["cosmetics"]?.ToString(Newtonsoft.Json.Formatting.None)
            );
        }
    }
}
