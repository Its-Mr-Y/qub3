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
    // Screens follow the browser client: Flight deck, Hangar, The workshop (Craft/Equip/Refine/Storage/
    // Hub Market/Exchange) and Skills.
    public sealed partial class StationUI : MonoBehaviour
    {
        public static JObject Catalog { get; private set; }
        public bool Open { get; private set; }
        public int CurrentTab => marketOpen ? 2 : tab; // Dock shortcut highlight: Workshop, not Vault.
        public bool TextFocused => textFocused;
        public string Page => marketOpen ? "Hub Market" : pages[tab];
        public bool BuySide => bookSide == "buy";
        static readonly string[] pages =
        {
            "Flight deck",
            "Hangar",
            "Workshop",
            "Vault",
            "Exchange",
            "Journey",
        };
        // LB/RB order: deck, the workshop's pages, hangar, skills. Page indices stay stable for callers.
        static readonly int[] tabOrder = { 0, 2, 3, 4, 1, 5 };
        static int OrderPos(int page) => Array.IndexOf(tabOrder, page);
        NativeApp app;
        CreatureCollectionPreview collectionPreview;
        NativeFinishInventory finishInventory;
        readonly NativeFishBuyer fishBuyer = new NativeFishBuyer();
        NativeLiveryShowroom liveryShowroom; // Hub-only owned preview; never gameplay actor.
        readonly NativeRigPreparation rigPreparation = new NativeRigPreparation();
        public CreatureCollectionPreview CollectionPreview => collectionPreview;
        Game game;
        JObject profile;
        Station shownStation;
        int shownRevision = -1;
        bool inScroll, padFocus, revealFocus;
        string reveal;
        string comparedHullId; // local, read-only catalog selection; never sent to Node
        Rect collectionImageBounds;
        public bool CollectionPreviewVisible =>
            collectionImageBounds.height > 0
            && collectionImageBounds.y >= scroll.y + 8 - 2
            && collectionImageBounds.yMax <= scroll.y + scrollViewport.height - 8 + 2;
        Rect scrollViewport;
        Vector2 scroll;
        float headerHeight, contentHeight;
        Rect stationHeadScreen; // root GUI units, before the UI scale is applied
        string filter = "",
            quantity = "1",
            price = "1",
            item = "scrap";
        readonly ExchangeOrderGoal orderGoal = new ExchangeOrderGoal();
        bool pinnedView, mine, editorOpen, moreFilters, textFocused, clearTextFocus, pendingBookRefresh;
        string exchangeView = "browse", bookSide = "sell", postSide = "sell";
        readonly Dictionary<string, string> fillUnits = new Dictionary<string, string>();
        int sortIndex;
        int tab,
            focus,
            bookPage,
            pendingBookPage;
        double searchRefreshAt;
        string activate,
            focusedId;
        string layoutStationNotice,
            layoutStationStatus;
        readonly List<string> ids = new List<string>();
        readonly List<string> frameIds = new List<string>();
        readonly HashSet<string> frameActions = new HashSet<string>();
        GUIStyle pagerLabel;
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
            finishInventory = gameObject.AddComponent<NativeFinishInventory>();
            liveryShowroom = gameObject.AddComponent<NativeLiveryShowroom>();
            Catalog = JObject.Parse(Resources.Load<TextAsset>("service-catalog").text);
        }

        bool SkillsBlocked(Game g) =>
            g == null
            || !g.Welcomed
            || g.Fatal
            || g.Session == null
            || !g.Session.Connected
            || g.Generation != g.Session.Generation
            || g.Station.Supported != true
            || app.MenuOpenForSocial
            || app.SettingsOpen
            || (app.Risks?.OwnsInput ?? false)
            || (g.Playing && g.LocalAlive && app.StationInputBlocked);

        public void ShowPage(int page)
        {
            // Skills (page 5) is read-only and also opens away from the dock; every other page needs it.
            if (page == 5)
            {
                if (SkillsBlocked(app.CurrentGame))
                    return;
            }
            else if (app.StationInputBlocked || app.CurrentGame?.Station.Supported != true
                || !app.CurrentGame.Docked && page != 5)
                return;
            bool wasOpen = Open;
            game = app.CurrentGame;
            Open = true;
            SetTab(Math.Max(0, Math.Min(pages.Length - 1, page)), true, !wasOpen);
        }

        public void ShowWorkshopTab(int subTab)
        {
            ShowPage(2);
            if (Open && tab == 2)
                workshopTab = Mathf.Clamp(subTab, 0, 2);
        }

        public void UnpinGoal()
        {
            SyncGoalPilot();
            orderGoal.Clear();
            SaveGoal();
            if (Open && tab == 4 && pinnedView)
                SetExchangeView("sell");
        }

        public void OpenPinnedExchange()
        {
            if (app.StationInputBlocked || app.CurrentGame?.Station.Supported != true
                || !app.CurrentGame.Docked)
                return;
            game = app.CurrentGame;
            SyncGoalPilot();
            Open = true;
            SetTab(4, false, true);
            SetExchangeView("pinned");
        }

        void SetTab(int value) => SetTab(value, true, false);

        void SetTab(int value, bool refresh, bool opening = false)
        {
            bool enteringExchange = value == 4 && (opening || tab != 4 || pinnedView);
            if (value != 5)
                collectionPreview.Hide();
            if (value != 3)
            {
                fishBuyer.Close();
                finishInventory.Hide();
            }
            if (tab == 1 && value != 1)
            {
                liveryShowroom.Hide();
                comparedHullId = null;
            }
            tab = value;
            deferred.Clear(); // a quick-bar/shoulder jump retires the old panel’s pending edits
            LeaveMarket();
            editorOpen = false;
            openSelect = null;
            collectionDragging = false;
            pendingBookRefresh = false;
            searchRefreshAt = 0;
            textFocused = false;
            clearTextFocus = true;
            scroll = Vector2.zero;
            contentHeight = 0;
            focus = 0;
            focusedId = null;
            lastGridClickKey = null;
            ids.Clear();
            frameIds.Clear();
            frameActions.Clear();
            activate = null;
            buttonRects.Clear();
            revealFocus = false;
            reveal = null;
            collectionImageBounds = default;
            if (tab == 4)
            {
                if (enteringExchange)
                {
                    exchangeView = "browse";
                    bookSide = "sell";
                    mine = pinnedView = moreFilters = false;
                    filter = bookCategory = bookItem = "";
                    sortIndex = 0;
                }
                if (refresh)
                    RefreshBook(0);
            }
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Uses the very same semantic button path as D-pad/A activation in OnGUI, never calls a service directly.
        public bool ActivateForSmoke(string id)
        {
            if (app.StationInputBlocked || !Open || (frameActions.Contains(id) && !StationActionReady))
                return false;
            if (!ids.Contains(id))
            {
                RevealForSmoke(id); // open the sub-page holding the control; the caller retries
                return false;
            }
            focus = ids.IndexOf(id);
            focusedId = id;
            activate = id;
            revealFocus = true;
            KeepFocusedVisible();
            return true;
        }

        void RevealForSmoke(string id)
        {
            if (tab == 2 && id.StartsWith("refine", StringComparison.Ordinal))
                workshopTab = 2;
            else if (tab == 2 && id.StartsWith("craft", StringComparison.Ordinal))
            {
                workshopTab = 0;
                var recipe = Catalog["CRAFT"]?[id.Substring(5)];
                string slot = (string)recipe?["slot"];
                craftCategory = (bool?)recipe?["part"] == true
                    ? ((string)recipe?["category"] ?? "components")
                    : slot == "tool" ? "tools" : slot == "gun" ? "weapons" : slot == null ? "components" : "modules";
                string fam = (string)recipe?["fam"];
                int tier = (int?)recipe?["tier"] ?? 0;
                if (!string.IsNullOrEmpty(fam) && tier > 0)
                    tiers[fam] = tier;
            }
            else if (tab == 2 && id.StartsWith("fit", StringComparison.Ordinal))
            {
                workshopTab = 1;
                var slot = ((JArray)Catalog["FIT_SLOTS"]).Values<string>()
                    .FirstOrDefault(s => id.StartsWith("fit" + s, StringComparison.Ordinal));
                openSelect = "slot:" + slot;
            }
            else if (tab == 1)
                htab = id.StartsWith("up", StringComparison.Ordinal) ? 5
                    : id.StartsWith("paint", StringComparison.Ordinal) ? 3 : 0;
            else if (tab == 4 && (id == "postsell" || id == "postbuy"))
            {
                editorOpen = true;
                postSide = id.Substring(4);
            }
            else if (tab == 5 && id.StartsWith("collection:", StringComparison.Ordinal))
                skillSelected = "fishing";
        }
#endif

        public void Close()
        {
            collectionPreview.Hide();
            liveryShowroom.Hide();
            finishInventory.Hide();
            LeaveMarket();
            fishBuyer.Retire(); // never clears the issued-sell latch in this session
            comparedHullId = null; // never retain another pilot's preview across sign-out
            openSelect = null;
            collectionDragging = false;
            pendingBookRefresh = false;
            searchRefreshAt = 0;
            textFocused = false;
            clearTextFocus = true;
            deferred.Clear();
            Open = false;
            activate = null;
            revealFocus = false;
            reveal = null;
            layoutStationNotice = null;
            layoutStationStatus = null;
        }

        void OnDestroy()
        {
            if (collectionPreview)
                collectionPreview.Hide();
            if (finishInventory)
                finishInventory.Hide();
            fishBuyer.Retire();
            if (liveryShowroom)
                liveryShowroom.Hide();
            if (stationArtScreenMat != null)
            {
                Destroy(stationArtScreenMat);
                stationArtScreenMat = null;
            }
            stationArtScreenAttempted = false;
            ReleaseTheme();
        }

        void Update()
        {
            if (app.StudioOwnsInput) return;
            game = app.CurrentGame;
            if (game?.Station.Supported != true || !game.Docked && !(Open && tab == 5))
            {
                Close();
                return;
            }
            if (Open && tab == 5 ? SkillsBlocked(game) : app.StationInputBlocked)
            {
                Close();
                return;
            }
            var k = Keyboard.current;
            var pad = Gamepad.current;
            if (
                (!textFocused && (k?.fKey.wasPressedThisFrame ?? false))
                || (pad?.buttonNorth.wasPressedThisFrame ?? false)
            )
            {
                if (Open)
                {
                    bool returnToMenu = !game.LocalAlive || !game.Playing;
                    Close();
                    if (returnToMenu)
                        app.ReturnToMenu();
                }
                else
                {
                    padFocus = pad?.buttonNorth.wasPressedThisFrame ?? false;
                    ShowPage(0);
                }
            }
            if (!Open || (!Application.isFocused && !app.SmokeMode))
                return;
            if (
                (k?.escapeKey.wasPressedThisFrame ?? false)
                || (pad?.buttonEast.wasPressedThisFrame ?? false)
            )
            {
                if (textFocused && (k?.escapeKey.wasPressedThisFrame ?? false))
                {
                    GUIUtility.keyboardControl = 0;
                    clearTextFocus = true;
                    textFocused = false;
                }
                else if (CancelMarketReview())
                    return;
                else if (openSelect != null)
                    CloseSelect();
                else
                {
                    bool returnToMenu = !game.Docked || !game.LocalAlive || !game.Playing;
                    Close();
                    if (returnToMenu)
                        app.ReturnToMenu();
                }
                return;
            }
            if (tab == 4 && pendingBookRefresh
                && !game.Station.PendingRequest && !game.Station.PendingTrade
                && !game.Station.RecoveryRequired
                && (searchRefreshAt <= 0 || Time.realtimeSinceStartupAsDouble >= searchRefreshAt))
            {
                RefreshBook(pendingBookPage);
            }
            var mouse = Mouse.current;
            if (mouse != null && mouse.delta.ReadValue().sqrMagnitude > 4)
                padFocus = false; // focus ring only while the pad drives (browser :focus-visible)
            // The workshop strip and board use the same semantic cursor as the pad.
            // Never treat text editing or a held key as consent to a transaction.
            if ((WorkshopScreen || tab == 1) && !textFocused && k != null)
            {
                bool next = k.rightArrowKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame;
                bool previous = k.leftArrowKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame;
                NavigateStation((next ? 1 : 0) - (previous ? 1 : 0),
                    k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame);
            }
            if (pad != null)
            {
                if (game.Docked && game.LocalAlive && game.Playing && pad.leftShoulder.wasPressedThisFrame)
                {
                    padFocus = true;
                    SetTab(tabOrder[(OrderPos(tab) + pages.Length - 1) % pages.Length]);
                }
                if (game.Docked && game.LocalAlive && game.Playing && pad.rightShoulder.wasPressedThisFrame)
                {
                    padFocus = true;
                    SetTab(tabOrder[(OrderPos(tab) + 1) % pages.Length]);
                }
                var nav = app.MenuPad; // d-pad or left stick, repeating while held
                int delta = (nav.Down || nav.Right ? 1 : 0) - (nav.Up || nav.Left ? 1 : 0);
                NavigateStation(delta, pad.buttonSouth.wasPressedThisFrame);
                // Scroll with whichever stick is not navigating; ignore resting stick drift.
                var scrollStick = app.PadSticksSwapped ? pad.leftStick : pad.rightStick;
                float stickY = scrollStick.ReadValue().y;
                if (Mathf.Abs(stickY) > 0.2f)
                    scroll.y = ClampScroll(scroll.y - stickY * Time.unscaledDeltaTime * 600f);
            }
        }

        void NavigateStation(int delta, bool accept)
        {
            if (delta != 0 && ids.Count > 0)
            {
                padFocus = true;
                focus = (focus + delta + ids.Count) % ids.Count;
                focusedId = ids[focus];
                revealFocus = true;
            }
            else if (accept && focusedId != null)
            {
                padFocus = true;
                revealFocus = true;
                activate = focusedId;
            }
        }

        float ClampScroll(float y)
        {
            if (y <= 0f)
                return 0f;
            if (contentHeight > 0f && scrollViewport.height > 0f)
                return Mathf.Min(y, Mathf.Max(0f, contentHeight - scrollViewport.height));
            return y;
        }

        void CloseSelect()
        {
            focusedId = openSelect;
            revealFocus = padFocus;
            openSelect = null;
        }

        // The order changes as inventory, pending status and expanded options change.
        // Keep the semantic target; never inherit a different transaction at its old index.
        void ReconcileFocus()
        {
            if (openSelect != null && !frameIds.Contains(openSelect))
                openSelect = null;
            int current = frameIds.IndexOf(focusedId);
            if (current < 0)
            {
                current = Math.Min(focus, frameIds.Count - 1);
                while (current >= 0 && frameActions.Contains(frameIds[current]))
                    current--;
                focusedId = current < 0 ? null : frameIds[current];
                revealFocus = padFocus;
            }
            focus = Math.Max(0, current);
            ids.Clear();
            ids.AddRange(frameIds);
        }

        // Used by physical controller navigation and development acceptance alike.
        void KeepFocusedVisible()
        {
            if (focusedId != null && buttonRects.TryGetValue(focusedId, out Rect rect))
                KeepVisible(rect.y, rect.height);
        }

        void KeepVisible(float y, float height)
        {
            if (scrollViewport.height <= 16)
                return;
            // Rects inside BeginScrollView and scroll.y are both in content units, even at 150% UI.
            float visibleHeight = scrollViewport.height - 16;
            if (y < scroll.y + 8 || height > visibleHeight)
                scroll.y = ClampScroll(y - 8);
            else if (y + height > scroll.y + 8 + visibleHeight)
                scroll.y = ClampScroll(y + height + 8 - scrollViewport.height);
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
            searchRefreshAt = 0;
            if (game == null || game.Station.RecoveryRequired)
            {
                pendingBookRefresh = false;
                return false;
            }
            if (game.Station.PendingRequest || game.Station.PendingTrade)
            {
                pendingBookRefresh = true;
                pendingBookPage = bookPage;
                return false;
            }
            pendingBookRefresh = false;
            return Act(
                "postBook",
                "side",
                bookSide,
                "item",
                bookItem,
                "orderId",
                pinnedView && orderGoal.Active ? orderGoal.Id : "",
                "mine",
                mine && !pinnedView,
                "search",
                filter,
                "sort",
                ExchangeOrderGoal.SortKeys[sortIndex],
                "category",
                bookCategory,
                "page",
                bookPage
            );
        }

        static long Number(JToken token) => (long?)token ?? 0;

        // Cockpit 04 cargo screen hook (additive): browser orderGoalText(dockedAtHub()). "" when nothing pinned.
        public string PinnedGoalText(bool vault, JObject prof)
        {
            SyncGoalPilot();
            return !orderGoal.Active ? "" : orderGoal.Text(
                Number((vault ? prof?["vault"] : prof?["cargo"])?[orderGoal.Item]), vault, Name,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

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

        static bool Units(string value, out int n) =>
            int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n)
            && n > 0
            && n <= 10000;

        void ChangeLo(string key, JToken value)
        {
            var lo = (JObject)profile["lo"].DeepClone();
            lo[key] = value.DeepClone();
            Act("lo", "lo", lo);
        }

        // Browser "Try a flight style": the server runs a private practice match; we only send the verb.
        void TrialBox()
        {
            GUILayout.BeginVertical(box);
            Text("Try a flight style", h3);
            if (!game.TrialSupported)
                Text("Ship trials are unavailable on this server.", note);
            else
            {
                Text("Private practice with bots. No purchase, rewards or progress. Your own equipment is kept.", note);
                float width = Column(contentWidth - 24, 3, 8);
                RowStart();
                foreach (var hull in new[] { "fighter", "interceptor", "frigate" })
                {
                    if (Click("trial:" + hull, "Try " + char.ToUpperInvariant(hull[0]) + hull.Substring(1), true, width))
                        game.StartShipTrial(hull);
                    Gap(8);
                }
                RowEnd();
            }
            GUILayout.EndVertical();
        }

        // The live hangar has no search box; NativeStationHangar still asks.
        static bool Matches(string key, string name) => true;

        void RowStart() => GUILayout.BeginHorizontal();

        void RowEnd() => GUILayout.EndHorizontal();

        // Flight goal persistence: one PlayerPrefs entry per pilot id. A different pilot never sees another's goal.
        const string GoalPrefPrefix = "qub3.exchangeGoal.";
        string goalPilot;

        void SyncGoalPilot()
        {
            string pid = (game ?? app?.CurrentGame)?.PilotId;
            if (pid == goalPilot) return;
            goalPilot = pid;
            orderGoal.Restore(string.IsNullOrEmpty(pid) ? null : PlayerPrefs.GetString(GoalPrefPrefix + pid, ""));
        }

        void SaveGoal()
        {
            if (string.IsNullOrEmpty(goalPilot)) return;
            string key = GoalPrefPrefix + goalPilot;
            string payload = orderGoal.Serialize();
            if (payload.Length == 0) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetString(key, payload);
            PlayerPrefs.Save();
        }

        void OnGUI()
        {
            // A press belongs to one Layout only. The target may have vanished or become
            // disabled since Update; never replay the press when it becomes available again.
            bool layout = Event.current.type == EventType.Layout;
            try { DrawStation(); }
            finally { if (layout) activate = null; }
        }

        void DrawStation()
        {
            if (app.StudioOwnsInput) return;
            if (Open && tab == 5)
            {
                if (SkillsBlocked(game))
                {
                    textFocused = false;
                    return;
                }
            }
            else if (!Open || game?.Station.Supported != true || !game.Docked && tab != 5
                || app.StationInputBlocked)
            {
                textFocused = false;
                if (!Open)
                {
                    layoutStationNotice = null;
                    layoutStationStatus = null;
                }
                return;
            }
            if (clearTextFocus)
            {
                GUIUtility.keyboardControl = 0;
                clearTextFocus = false;
            }
            bool mouseDown = Event.current.type == EventType.MouseDown;
            if (Event.current.type == EventType.Layout)
            {
                SyncGoalPilot();
                var changes = deferred.ToArray();
                deferred.Clear();
                foreach (var change in changes)
                    change();
                // Revisions are local to each station session.
                if (shownStation != game.Station || shownRevision != game.Station.Revision || profile == null)
                {
                    shownStation = game.Station;
                    profile = game.Station.Profile;
                    shownRevision = game.Station.Revision;
                    orderGoal.ApplyBook(game.Station.Book);
                    SaveGoal();
                }
                if (tab == 4 && pendingBookRefresh
                    && !game.Station.PendingRequest && !game.Station.PendingTrade
                    && !game.Station.RecoveryRequired
                    && (searchRefreshAt <= 0 || Time.realtimeSinceStartupAsDouble >= searchRefreshAt))
                {
                    RefreshBook(pendingBookPage);
                }
            }
            if (profile == null || !Open)
            {
                textFocused = false;
                return;
            }
            var previousSkin = GUI.skin;
            var previousMatrix = GUI.matrix;
            float uiScale = NativeUiTheme.UiScale;
            // Keep the Hangar nav and its scroll viewport reachable at 150% on a short display.
            if (tab == 1 && Screen.width > 0 && Screen.height > 0)
                uiScale = Mathf.Min(uiScale, Mathf.Min(Screen.width / 470f, Screen.height / 400f));
            EnsureTheme();
            if (pagerLabel == null)
                pagerLabel = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter, wordWrap = false };
            GUI.skin = skin;
            GUI.matrix = Matrix4x4.Scale(new Vector3(uiScale, uiScale, 1f)) * previousMatrix;
            try { DrawScreen(uiScale); }
            finally
            {
                GUI.matrix = previousMatrix;
                GUI.skin = previousSkin;
            }
            if (Event.current.type == EventType.MouseDown
                || (mouseDown && GUIUtility.hotControl != GUIUtility.keyboardControl))
            {
                GUIUtility.keyboardControl = 0;
                textFocused = false;
            }
            else
            {
                string focusedName = GUI.GetNameOfFocusedControl();
                textFocused = GUIUtility.keyboardControl != 0
                    && focusedName != null
                    && focusedName.StartsWith("stationText:", StringComparison.Ordinal);
            }
        }

        bool WorkshopScreen => tab == 2 || tab == 3 || tab == 4;

        void DrawScreen(float uiScale)
        {
            Rect lastFocus = default;
            if (Event.current.type == EventType.Repaint)
            {
                if (padFocus && focusedId != null)
                    buttonRects.TryGetValue(focusedId, out lastFocus);
                frameIds.Clear();
                frameActions.Clear();
                buttonRects.Clear();
                collectionImageBounds = default;
            }
            float sw = Screen.width / uiScale, sh = Screen.height / uiScale;
            float margin = sw < 760 ? 12 : 24;
            float max = WorkshopScreen ? 1120 : tab == 1 ? 760 : 1040;
            float w = Math.Min(max, sw - margin * 2);
            float bottomMargin = game != null && game.Docked ? Math.Max(margin, 58f) : margin;
            float limit = Math.Max(300, sh - margin - bottomMargin);
            float h = contentHeight > 0 ? Math.Min(limit, Mathf.Ceil(headerHeight + contentHeight + 26f)) : limit;
            // Live: the hangar sits at the left and leaves the ship in view; the rest are centred.
            var area = new Rect(tab == 1 ? margin : (sw - w) * .5f, margin, w, h);
            if (Event.current.type == EventType.Repaint)
            {
                if (tab == 1)
                    for (int i = 0; i < 12; i++)
                        Fill(new Rect(sw * .55f * i / 12, 0, sw * .55f / 12 + 1, sh),
                            NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .7f * (1 - i / 12f)));
                else
                    Fill(new Rect(0, 0, sw, sh), NativeUiTheme.WithAlpha(NativeUiTheme.Backdrop, .66f));
                Fill(new Rect(area.x - 6, area.y + 6, area.width + 12, area.height + 10), new Color(0, 0, 0, .35f), 16);
                float radius = WorkshopScreen ? 2 : 12;
                GUI.DrawTexture(area, Bake(H(Mix(NativeUiTheme.Surface, NativeUiTheme.SurfaceHi, 0.43f)),
                    H(Mix(NativeUiTheme.Backdrop, NativeUiTheme.Surface, 0.65f)), null), ScaleMode.StretchToFill, true, 0,
                    new Color(1, 1, 1, .975f), 0, radius);
                Outline(area, NativeUiTheme.Border, 1, radius);
                Fill(new Rect(area.x, area.y, area.width, 3), NativeUiTheme.Accent);
            }
            float pad = w < 700 ? 16 : 28;
            contentWidth = w - pad * 2 - 22;
            // Workshop header backing is drawn from last frame's measured band, before the content that sits on it.
            if (Event.current.type == EventType.Repaint && WorkshopScreen && stationHeadScreen.height > 0)
                DrawStationHeadBacking(stationHeadScreen);
            var panel = new Rect(area.x + pad, area.y + 3, w - pad * 2, h - 4);
            GUILayout.BeginArea(panel);
            GUILayout.BeginVertical();
            if (WorkshopScreen)
                GUILayout.BeginVertical();
            Header();
            if (WorkshopScreen)
            {
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint)
                {
                    var band = GUILayoutUtility.GetLastRect();
                    stationHeadScreen = new Rect(panel.position + band.position, band.size);
                }
            }
            StationMessages();
            Gap(12);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
                headerHeight = GUILayoutUtility.GetLastRect().yMax;
            if (Event.current.type == EventType.ScrollWheel
                && scrollViewport.height > 16f
                && scrollViewport.Contains(Event.current.mousePosition))
            {
                scroll.y = ClampScroll(scroll.y + Event.current.delta.y * 42f);
                Event.current.Use();
            }
            scroll = GUILayout.BeginScrollView(scroll, false, false, GUIStyle.none, skin.verticalScrollbar, GUILayout.ExpandHeight(true));
            scroll.x = 0f;
            inScroll = true;
            GUILayout.BeginVertical(GUILayout.Width(contentWidth));
            switch (tab)
            {
                case 0:
                    Deck();
                    break;
                case 1:
                    if (profile["lo"] is JObject)
                        HangarView();
                    else
                        Text("Waiting for ship loadout…", note);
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
                    Skills();
                    break;
            }
            Gap(14);
            string scrollHint = app.PadSticksSwapped ? "left stick scroll" : "right stick scroll";
            Text(game.Docked && game.LocalAlive && game.Playing
                ? "Cargo unload and hull repair are automatic at the dock.  F / Esc close · LB/RB screens · D-pad/A actions · " + scrollHint
                : "Esc / B back to menu · F close · D-pad/A actions · " + scrollHint, tiny);
            Gap(6);
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
                contentHeight = GUILayoutUtility.GetLastRect().height;
            inScroll = false;
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
            {
                var viewport = GUILayoutUtility.GetLastRect();
                // Follow layout changes, not manual scrolling of unchanged content.
                if (padFocus && focusedId != null && buttonRects.TryGetValue(focusedId, out var target)
                    && (viewport.height != scrollViewport.height || target.y != lastFocus.y || target.height != lastFocus.height))
                    revealFocus = true;
                scrollViewport = viewport;
            }
            GUILayout.EndArea();
            if (Event.current.type == EventType.Repaint)
            {
                ReconcileFocus();
                if (revealFocus)
                {
                    KeepFocusedVisible();
                    revealFocus = false;
                }
                if (reveal == "collection:preview" && collectionImageBounds.height > 0)
                {
                    KeepVisible(collectionImageBounds.y, collectionImageBounds.height);
                    reveal = null;
                }
            }
        }

        // Browser .stationhead / .deckhead: eyebrow, uppercase title, exit buttons, then the workshop tabs.
        void Header()
        {
            bool workshop = WorkshopScreen;
            string section = workshop ? "HUB STATION" : tab == 1 ? "HANGAR" : tab == 5 ? "PILOT SKILLS" : "PILOT MENU";
            string heading = workshop ? "THE WORKSHOP" : tab == 1 ? "HANGAR" : tab == 5 ? "SKILLS" : "FLIGHT DECK";
            bool compact = workshop && (contentWidth < 640 || Screen.height / NativeUiTheme.UiScale < 560)
                || tab == 1 && Screen.height / NativeUiTheme.UiScale < 560;
            bool narrow = contentWidth < 640;
            Gap(compact ? 6 : 18);
            RowStart();
            GUILayout.BeginVertical();
            if (compact)
                Text(heading, h3);
            else
            {
                Text("QUB3  <color=" + H(Mix(NativeUiTheme.Border, NativeUiTheme.BorderStrong, 0.72f)) + ">/</color>  " + section, eyebrow);
                Text(heading + "<color=" + H(NativeUiTheme.Accent) + ">.</color>", h2, GUILayout.ExpandWidth(true));
            }
            GUILayout.EndVertical();
            if (narrow && !compact)
            {
                RowEnd();
                RowStart();
            }
            else
                GUILayout.FlexibleSpace();
            GUILayout.BeginVertical();
            if (!compact) Gap(12);
            RowStart();
            if (tab == 1)
            {
                Text(Number(profile["credits"]) + " credits", money, GUILayout.Height(40));
                Gap(14);
            }
            if (!game.Docked || !game.LocalAlive || !game.Playing)
            {
                // Away from the dock or not actively flying there is no flight deck or station page to go to.
                if (Button("menu", "← Menu", btn, true, false))
                    Defer(() => { Close(); app.ReturnToMenu(); });
            }
            else if (tab != 0 && Button("tab0", compact ? "← Deck" : "← Flight deck", tab == 1 || tab == 5 ? btn : btnGhost, true, false))
                Defer(() => SetTab(0));
            if (game.LocalAlive && game.Playing && (!game.Docked || tab == 0 || workshop))
            {
                Gap(10);
                if (Button("close", compact ? "Flight ↗" : "Return to flight ↗", btnPri, true, false))
                    Defer(Close);
            }
            RowEnd();
            GUILayout.EndVertical();
            RowEnd();
            if (!workshop)
            {
                Gap(8);
                Divider(NativeUiTheme.Border);
                return;
            }
            Gap(8);
            // Browser #stskills: spans separated by 1px rules with 18px padding; vault source pushed right.
            RowStart();
            string inkHex = H(NativeUiTheme.Ink);
            Text("<color=" + inkHex + ">" + Number(profile["credits"]).ToString("N0") + "</color> credits", stat);
            StatSeparator();
            Text("Engineering <color=" + inkHex + ">" + Level(Number(profile["skills"]?["engineering"])) + "</color>", stat);
            if (!narrow)
            {
                GUILayout.FlexibleSpace();
                Text("Materials from your vault", vaultSource);
            }
            RowEnd();
            Gap(6);
            RowStart();
            bool splitTabs = contentWidth < 556;
            float width = Column(contentWidth, splitTabs ? 3 : 6, narrow ? 0 : 8);
            WorkshopTab("wtab:craft", "Craft", tab == 2 && workshopTab == 0, 2, width, () => workshopTab = 0);
            WorkshopTab("wtab:equip", "Equip", tab == 2 && workshopTab == 1, 2, width, () => workshopTab = 1);
            WorkshopTab("wtab:refine", "Refine", tab == 2 && workshopTab == 2, 2, width, () => workshopTab = 2);
            if (splitTabs) { RowEnd(); RowStart(); }
            WorkshopTab("tab3", "Storage", tab == 3 && !marketOpen, 3, width, null);
            WorkshopTab("wtab:sell", "Hub Market", marketOpen, 3, width, () => marketOpen = true);
            WorkshopTab("tab4", "Exchange", tab == 4, 4, width, null);
            RowEnd();
            var line = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                Fill(line, NativeUiTheme.Border);
        }

        void WorkshopTab(string id, string caption, bool selected, int page, float width, Action sub)
        {
            if (selected && focusedId == null)
                focusedId = id;
            var style = contentWidth < 556 ? (selected ? segOn : seg) : (selected ? tabOn : tabStyle);
            if (Button(id, caption, style, true, false, GUILayout.Width(Math.Min(width, 130))))
                Defer(() =>
                {
                    SetTab(page);
                    sub?.Invoke();
                });
            if (contentWidth >= 640 && id != "tab4")
                Gap(8);
        }

        void StatSeparator()
        {
            Gap(18);
            var line = GUILayoutUtility.GetRect(1, 14, GUILayout.Width(1));
            if (Event.current.type == EventType.Repaint)
                Fill(line, NativeUiTheme.Border);
            Gap(18);
        }

        // Browser .stationhead background (110deg, approximated top-to-bottom) and its 135deg stripe patch at top-right.
        void DrawStationHeadBacking(Rect band)
        {
            GUI.DrawTexture(band, Bake(H(Mix(NativeUiTheme.SurfaceHi, NativeUiTheme.Border, 0.10f)),
                H(NativeUiTheme.Surface), null), ScaleMode.StretchToFill);
            float patchWidth = Math.Min(180, band.width);
            GUI.DrawTexture(new Rect(band.xMax - patchWidth, band.y + 18, patchWidth, 100), StripePatch(),
                ScaleMode.StretchToFill);
        }

        void Divider(string color) => Divider(C(color));

        void Divider(Color color)
        {
            var line = GUILayoutUtility.GetRect(10, 1, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
                Fill(line, color);
        }

        // Accepted station notes own the source slot. Server service diagnostics remain the fallback.
        // Unknown service outcome is a safety warning, never masked by an older accepted station notice.
        void StationMessages()
        {
            if (Event.current.type == EventType.Layout)
            {
                // Dockbot owns its inline quote/error/receipt, not the unload or recovery slots.
                bool marketStatus = marketOpen && game.Station.MarketSupported;
                layoutStationNotice = game.Station.RecoveryRequired
                    ? game.Station.Note : app.CurrentStationNotice ?? (marketStatus ? null : game.Station.Note);
                layoutStationStatus = game.Station.RecoveryRequired
                    ? "Reconnect from the pause menu and check your inventory before trying again."
                    : marketStatus ? null
                    : game.Station.CommandError ? "That did not go through."
                    : game.Station.PendingRequest || game.Station.PendingTrade
                        ? "Please wait…" : null;
            }
            if (string.IsNullOrEmpty(layoutStationNotice) && layoutStationStatus == null)
                return;
            Gap(8);
            GUILayout.BeginVertical(stnote);
            if (!string.IsNullOrEmpty(layoutStationNotice))
                Text(layoutStationNotice, text);
            if (layoutStationStatus != null)
                Text(layoutStationStatus, small);
            GUILayout.EndVertical();
        }

        // Browser exchange-shell: left view list, then title, order editor, search, listing rows and pager.
        void SetExchangeView(string view, bool refresh = true)
        {
            exchangeView = view;
            bookSide = view == "browse" ? "sell" : view == "mine" ? "" : "buy";
            mine = view == "mine";
            pinnedView = view == "pinned";
            editorOpen = false;
            openSelect = null;
            if (refresh)
                RefreshBook(0);
        }

        void ExchangeViewButton(string id, string caption, string view, float width)
        {
            if (Button(id, caption, exchangeView == view ? segOn : option, true, false, GUILayout.Width(width)))
                Defer(() =>
                {
                    SetExchangeView(view);
                    // "side" is the opposite side, not the tab we just selected.
                    focusedId = view == "mine" ? "mine" : "view:" + view;
                });
        }

        void OpenOrderEditor(string side, string key, string unitPrice)
        {
            editorOpen = true;
            postSide = side;
            if (key != null) item = key;
            var options = ItemOptions(side == "sell").ToList();
            if (options.Count == 0)
                item = "";
            else if (!options.Any(o => o.Key == item))
                item = options[0].Key;
            if (unitPrice != null) price = unitPrice;
            quantity = "1";
            // A listing may be far below the editor. Don't follow that row back down on reflow.
            openSelect = null;
            focusedId = "postside";
            revealFocus = padFocus;
            scroll = Vector2.zero;
        }

        void Exchange()
        {
            bool wide = contentWidth >= 720;
            float navWidth = wide ? 154 : contentWidth;
            float mainWidth = wide ? contentWidth - navWidth - 16 : contentWidth;
            if (wide) RowStart();
            GUILayout.BeginVertical(box, GUILayout.Width(navWidth), GUILayout.ExpandHeight(wide));
            Text("Hub Exchange", h3);
            Gap(8);
            if (!wide) RowStart();
            float viewWidth = wide ? navWidth - 24 : (navWidth - 24) / 3;
            ExchangeViewButton(bookSide == "buy" ? "side" : "view:browse", "Buy", "browse", viewWidth);
            ExchangeViewButton(bookSide == "buy" ? "view:sell" : "side", "Sell", "sell", viewWidth);
            ExchangeViewButton("mine", "My orders", "mine", viewWidth);
            if (!wide) RowEnd();
            GUILayout.EndVertical();
            Gap(16);
            float outer = contentWidth;
            contentWidth = mainWidth;
            GUILayout.BeginVertical(GUILayout.Width(mainWidth));
            RowStart();
            Text(pinnedView ? "Pinned buy order"
                : mine ? "My open orders"
                : bookSide == "" ? "All open orders"
                : exchangeView == "sell" ? "Buy orders"
                : "Items for sale", h3);
            GUILayout.FlexibleSpace();
            if (exchangeView != "pinned"
                && Button("posttoggle", exchangeView == "browse" ? "Place buy order"
                    : exchangeView == "sell" ? "List from vault" : "Place an order", btn, true, false))
                Defer(() =>
                {
                    if (editorOpen) editorOpen = false;
                    else OpenOrderEditor(exchangeView == "browse" ? "buy" : "sell", null, null);
                });
            RowEnd();
            if (editorOpen)
                OrderEditor();
            if (exchangeView != "pinned")
                ExchangeSearch();
            if (orderGoal.Active)
                PinnedGoal();
            if (bookSide != "sell")
                Text("Sales to buy orders incur a 5% tax. The sell button shows your proceeds.", small);
            Gap(8);
            var book = game.Station.Book;
            if (book == null)
                Text("Loading listings…", note);
            else
            {
                var listed = (JArray)book["rows"];
                if (listed.Count == 0)
                    Text(pinnedView ? "This buy order has closed." : "No open orders match.", note);
                int row = 0;
                foreach (JObject order in listed)
                    OrderRow(order, row++ % 2 == 0 ? rowA : rowB);
                RowStart();
                if (Button("refresh", "Refresh listings", btnText, true, true))
                    RefreshBook(bookPage);
                GUILayout.FlexibleSpace();
                if (Click("prev", "‹", (int)book["page"] > 0, 40))
                    RefreshBook((int)book["page"] - 1);
                Text(" " + ((int)book["page"] + 1) + " / " + book["pages"] + " ", pagerLabel, GUILayout.Height(40));
                if (Click("next", "›", (int)book["page"] + 1 < (int)book["pages"], 40))
                    RefreshBook((int)book["page"] + 1);
                RowEnd();
            }
            GUILayout.EndVertical();
            contentWidth = outer;
            if (wide) RowEnd();
        }

        void ExchangeSearch()
        {
            float third = Column(contentWidth, 3, 10);
            RowStart();
            GUILayout.BeginVertical(GUILayout.Width(third));
            Text("Search items", tiny);
            GUI.SetNextControlName("stationText:search");
            string next = GUILayout.TextField(filter, 80, NativeFonts.ForText(field, filter),
                GUILayout.Width(third), GUILayout.Height(36));
            if (next != filter)
            {
                filter = next;
                searchRefreshAt = Time.realtimeSinceStartupAsDouble + 0.16;
                pendingBookRefresh = true;
                pendingBookPage = 0;
            }
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical(GUILayout.Width(third));
            Text("Category", tiny);
            Select("category", ExchangeFilters.CategoryLabel(bookCategory),
                ExchangeFilters.Categories.Select(c => new KeyValuePair<string, string>(c, ExchangeFilters.CategoryLabel(c))).ToList(),
                c => { bookCategory = c; RefreshBook(0); }, third);
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical(GUILayout.Width(third));
            Text(" ", tiny);
            if (Button("morefilters", (moreFilters ? "▾ " : "▸ ") + "More filters", btnText, true, false))
                Defer(() => moreFilters = !moreFilters);
            GUILayout.EndVertical();
            RowEnd();
            if (!moreFilters)
                return;
            GUILayout.BeginVertical(box);
            float w = Column(contentWidth - 24, 3, 10);
            RowStart();
            GUILayout.BeginVertical(GUILayout.Width(w));
            Text("Sort by", tiny);
            Select("sort", ExchangeOrderGoal.SortLabels[sortIndex],
                Enumerable.Range(0, ExchangeOrderGoal.SortKeys.Length)
                    .Select(i => new KeyValuePair<string, string>(i.ToString(), ExchangeOrderGoal.SortLabels[i])).ToList(),
                i => { sortIndex = int.Parse(i); RefreshBook(0); }, w);
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical(GUILayout.Width(w));
            Text("Item", tiny);
            Select("bookitem", bookItem.Length == 0 ? "All items" : Name(bookItem),
                new[] { new KeyValuePair<string, string>("", "All items") }.Concat(ItemOptions(false)).ToList(),
                key => { bookItem = key; RefreshBook(0); }, w);
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical(GUILayout.Width(w));
            Text("Order type", tiny);
            Select("ordertype", bookSide == "sell" ? "For sale" : bookSide == "buy" ? "Wanted" : "All orders",
                new[]
                {
                    new KeyValuePair<string, string>("sell", "For sale"),
                    new KeyValuePair<string, string>("buy", "Wanted"),
                    new KeyValuePair<string, string>("", "All orders"),
                },
                side =>
                {
                    if (!mine)
                        SetExchangeView(side == "buy" ? "sell" : "browse", false);
                    bookSide = side;
                    RefreshBook(0);
                }, w);
            GUILayout.EndVertical();
            RowEnd();
            GUILayout.EndVertical();
        }

        IEnumerable<KeyValuePair<string, string>> ItemOptions(bool ownedOnly) =>
            ((JArray)Catalog["VAULT_KEYS"]).Values<string>()
                .Where(key => !ownedOnly || Vault(key) > 0)
                .Select(key => new KeyValuePair<string, string>(key, Name(key)))
                .OrderBy(pair => pair.Value, StringComparer.CurrentCulture);

        void PinnedGoal()
        {
            Text("Pinned goal · " + orderGoal.Text(Vault(orderGoal.Item), true, Name,
                DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()), text);
            RowStart();
            if (Button("goalreview", pinnedView ? "Back to listings" : "Review pinned order", btn, true, false))
                Defer(() => SetExchangeView(pinnedView ? "sell" : "pinned"));
            Gap(8);
            if (Button("goalclear", "Unpin", btnText, true, false))
                Defer(UnpinGoal);
            RowEnd();
        }

        // Browser .ex-icon: 38x38 box with StationArt PNG or crisp NativeItemIcons fallback (never blank).
        void OrderIcon(string key)
        {
            var box = GUILayoutUtility.GetRect(38, 38, GUILayout.Width(38), GUILayout.Height(38));
            if (Event.current.type != EventType.Repaint)
                return;
            Fill(box, NativeUiTheme.InputBg);
            Outline(box, NativeUiTheme.Border);
            Texture2D art = key == null ? null : StationArtTexture((string)Catalog?["CRAFT"]?[key]?["fam"], key);
            if (art != null)
                DrawStationArt(new Rect(box.x + 1, box.y + 1, 36, 36), art);
            else if (!string.IsNullOrEmpty(key))
                NativeItemIcons.Draw(new Rect(box.x + 5, box.y + 5, 28, 28), key);
        }

        void OrderRow(JObject order, GUIStyle background)
        {
            string id = order["id"]?.Type == JTokenType.String ? (string)order["id"] : "";
            string key = order["item"]?.Type == JTokenType.String
                ? (string)order["item"] : null;
            JToken expiryValue = order["until"];
            string expires = expiryValue?.Type == JTokenType.Integer
                && long.TryParse(expiryValue.ToString(Newtonsoft.Json.Formatting.None), NumberStyles.None,
                    CultureInfo.InvariantCulture, out long until)
                && until <= 253402300799999L
                ? DateTimeOffset.FromUnixTimeMilliseconds(until).ToLocalTime().ToString("MMM d, h:mm tt", CultureInfo.InvariantCulture)
                : "unavailable";
            bool wide = contentWidth >= 560;
            float inner = contentWidth - 20;
            float asset = wide ? inner * .38f : inner * .62f;
            float cost = wide ? inner * .2f : inner - asset;
            GUILayout.BeginVertical(background);
            RowStart();
            GUILayout.BeginVertical(GUILayout.Width(asset));
            RowStart();
            OrderIcon(key);
            Gap(10);
            GUILayout.BeginVertical();
            Text(key == null ? "Unknown item" : Name(key), bold);
            Text((key == null ? "" : ExchangeFilters.CategoryOf(Catalog, key) + " · ") + "Expires " + expires, small);
            GUILayout.EndVertical();
            RowEnd();
            GUILayout.EndVertical();
            GUILayout.BeginVertical(GUILayout.Width(cost));
            Text("<color=" + H(NativeUiTheme.Gold) + ">" + order["price"] + " cr each</color>", note);
            Text(order["left"] + ((string)order["side"] == "sell" ? " available" : " wanted"), small);
            GUILayout.EndVertical();
            if (!wide) { RowEnd(); RowStart(); }
            float actions = wide ? inner - asset - cost : inner;
            GUILayout.BeginVertical(GUILayout.Width(actions));
            bool owned = order["mine"]?.Type == JTokenType.Boolean && (bool)order["mine"];
            if (owned)
            {
                if (Click("cancel" + id, "Cancel order", true, 140))
                    Act("postOrder", "action", "cancel", "id", id);
            }
            else
            {
                if (!fillUnits.TryGetValue(id, out string units)) units = "1";
                bool validUnits = Units(units, out var n);
                // Quote and request are constructed from this SAME detached row.
                // The displayed book is last received, not correlated or guaranteed fresh.
                var quote = Station.QuoteFill(order, validUnits ? n : 0,
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    Catalog?["VAULT_KEYS"] as JArray);
                RowStart();
                GUI.SetNextControlName("stationText:fill:" + id);
                fillUnits[id] = GUILayout.TextField(units, 5, NativeFonts.ForText(field, units),
                    GUILayout.Width(54), GUILayout.Height(36));
                Gap(6);
                string fill = !quote.Allowed ? "Fill quantity"
                    : (string)order["side"] == "buy"
                        ? "Sell now · receive " + quote.Proceeds.ToString("N0") + " cr"
                        : "Buy now · " + quote.Gross.ToString("N0") + " cr";
                if (Button("fill" + id, fill, btnPri, quote.Allowed, true))
                {
                    if (Send(quote.Request)) UiSound();
                }
                RowEnd();
                Text(quote.Allowed
                    ? (string)order["side"] == "buy"
                        ? "Sell now · receive " + quote.Proceeds.ToString("N0")
                            + " cr (" + quote.Tax.ToString("N0") + " cr tax)"
                        : "Buy now · " + quote.Gross.ToString("N0") + " cr"
                    : quote.Reason, small);
                RowStart();
                string side = (string)order["side"] == "sell" ? "buy" : "sell";
                if (key != null && (side == "buy" || Vault(key) > 0)
                    && Button("offer" + id, side == "buy" ? "Bid your price" : "List your price", btnText, true, false))
                {
                    string unit = order["price"]?.ToString();
                    Defer(() => OpenOrderEditor(side, key, unit));
                }
                Gap(10);
                if ((string)order["side"] == "buy" && id.Length > 0
                    && Button("pin" + id, orderGoal.Id == id ? "Unpin flight goal" : "Pin flight goal", btnText, true, false))
                {
                    Defer(() =>
                    {
                        if (orderGoal.Id == id)
                            UnpinGoal();
                        else
                        {
                            SyncGoalPilot();
                            orderGoal.Pin(order);
                            SaveGoal();
                        }
                    });
                }
                RowEnd();
            }
            GUILayout.EndVertical();
            RowEnd();
            GUILayout.EndVertical();
        }

        void OrderEditor()
        {
            GUILayout.BeginVertical(postbox);
            Text("New order", h3);
            Text("Orders expire after seven days. Unfilled items or credits return to your vault or balance. The 5% listing tax rounds up to a whole credit and is nonrefundable.", note);
            float w = Column(contentWidth - 28, 2, 10);
            bool sell = postSide == "sell";
            var itemOptions = ItemOptions(sell).ToList();
            bool hasItem = itemOptions.Count > 0;
            if (!hasItem)
                item = "";
            else if (!itemOptions.Any(o => o.Key == item))
                item = itemOptions[0].Key;
            RowStart();
            GUILayout.BeginVertical(GUILayout.Width(w));
            Text("Order", tiny);
            Select("postside", sell ? "Sell from vault" : "Fund a buy order",
                new[]
                {
                    new KeyValuePair<string, string>("sell", "Sell from vault"),
                    new KeyValuePair<string, string>("buy", "Fund a buy order"),
                },
                side =>
                {
                    postSide = side;
                    if (openSelect == "postitem") openSelect = null;
                    var nextOptions = ItemOptions(postSide == "sell").ToList();
                    if (nextOptions.Count == 0)
                        item = "";
                    else if (!nextOptions.Any(o => o.Key == item))
                        item = nextOptions[0].Key;
                }, w);
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical(GUILayout.Width(w));
            Text("Item", tiny);
            if (hasItem)
                Select("postitem", Name(item), itemOptions, key => item = key, w,
                    false, key => "pick" + key);
            else
                Button("postitem", "Vault is empty", select, false, false, GUILayout.Width(w));
            GUILayout.EndVertical();
            RowEnd();
            RowStart();
            GUILayout.BeginVertical();
            Text("Quantity", tiny);
            GUI.SetNextControlName("stationText:qty");
            quantity = GUILayout.TextField(quantity, 5, NativeFonts.ForText(field, quantity),
                GUILayout.Width(85), GUILayout.Height(36));
            GUILayout.EndVertical();
            Gap(10);
            GUILayout.BeginVertical();
            Text("Credits per unit", tiny);
            GUI.SetNextControlName("stationText:price");
            price = GUILayout.TextField(price, 7, NativeFonts.ForText(field, price),
                GUILayout.Width(110), GUILayout.Height(36));
            GUILayout.EndVertical();
            Gap(10);
            bool valid =
                Units(quantity, out var count)
                && int.TryParse(
                    price,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var unit
                )
                && unit > 0
                && unit <= 1000000;
            // Preview mirrors browser postTotal(); the server stays authoritative for tax and escrow.
            long unitNow = valid ? int.Parse(price, CultureInfo.InvariantCulture) : 0;
            var preview = ExchangeFilters.Post(sell, valid ? count : 0, unitNow, Number(profile["credits"]), Vault(item));
            GUILayout.BeginVertical();
            Text(" ", tiny);
            if (Button("post" + postSide, "Place order", btnPri, hasItem && valid && preview.CanSubmit, true, GUILayout.Width(140)))
                Act(
                    "postOrder",
                    "action",
                    "post",
                    "side",
                    postSide,
                    "item",
                    item,
                    "n",
                    count,
                    "price",
                    int.Parse(price, CultureInfo.InvariantCulture)
                );
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            RowEnd();
            Text(preview.Text, small);
            GUILayout.EndVertical();
        }
    }
}
