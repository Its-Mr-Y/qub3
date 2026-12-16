using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Source _partA.js WRECK_GEO/CRATE_GEO and _partB.js hack modal. Render only:
    // neither these meshes nor powered node previews award loot or authorize hackdone.
    public sealed class NativeSalvageView : MonoBehaviour
    {
        NativeApp app;
        readonly Dictionary<int, GameObject> meshes = new Dictionary<int, GameObject>();
        readonly HashSet<int> seenIds = new HashSet<int>();
        Game boundGame;
        WorldView boundWorld;
        long boundEpoch = -1;
        int boundGeneration = -1, boundMid = -1;
        GUIStyle title, tile, muted, bright, body, button;
        int themeRevision = -1;
        readonly NativeSalvageUsability.Navigation navigation = new NativeSalvageUsability.Navigation();
        Vector2 legendScroll;
        string lastFeedback;
        long lastFeedbackRevision = -1;
        double feedbackUntil;
        public bool Open => app != null && app.CurrentGame != null
            && app.CurrentGame.Salvage.Active != null && app.CurrentGame.SalvageScopeCurrent();
        new NativeNoticeAudio audio;
        long seenOpened, seenResult;
        double resultUntil, bigUntil;
        public void Attach(NativeApp owner)
        {
            app = owner;
            // Browser nmItem: S.NAMES2[k] || S.CRAFT[k].name || k
            NativeSalvage.NameOf = k => (string)StationUI.Catalog?["NAMES2"]?[k]
                ?? (string)StationUI.Catalog?["CRAFT"]?[k]?["name"];
        }
        void Sound(Game game, NoticeSound sound)
        {
            try
            {
                if (audio == null) audio = app.GetComponent<NativeNoticeAudio>() ?? gameObject.AddComponent<NativeNoticeAudio>();
                var scope = new NoticeScope(game.Generation, game.WorldEpoch, game.MatchMid, game.Predictor.Spawn);
                audio.PlaySound(sound, scope, scope, Time.realtimeSinceStartupAsDouble, false);
            }
            catch (Exception) { audio = null; } // optional audio never breaks salvage
        }

        static List<OriginalArt.Cell> WreckCells()
        {
            var list = new List<OriginalArt.Cell>();
            var pts = new[] { new[] { 0, 0, 0 }, new[] { 1, 0, 0 }, new[] { 0, 1, 0 },
                new[] { -1, 0, 1 }, new[] { 0, -1, -1 } };
            foreach (int[] p in pts)
                for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) for (int k = 0; k < 2; k++)
                {
                    int x = p[0] * 2 + i, y = p[1] * 2 + j, z = p[2] * 2 + k;
                    if (OriginalArt.Hash(x + 9, y, z) % 7 == 0) continue;
                    int q = (int)(OriginalArt.Hash(x, y, z) % 3);
                    list.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Glow = true,
                        Color = q == 0 ? new Color(1, .8f, .4f) : q == 1
                            ? new Color(1, .62f, .25f) : new Color(.85f, .45f, .18f) });
                }
            return list;
        }
        static List<OriginalArt.Cell> CrateCells()
        {
            var list = new List<OriginalArt.Cell>();
            for (int x = -3; x <= 2; x++) for (int y = 0; y <= 3; y++) for (int z = -2; z <= 1; z++)
            {
                int edges = (x == -3 || x == 2 ? 1 : 0) + (y == 0 || y == 3 ? 1 : 0)
                    + (z == -2 || z == 1 ? 1 : 0);
                list.Add(new OriginalArt.Cell { X = x, Y = y, Z = z,
                    Color = y == 3 && z == 1 && x > -2 && x < 1 ? new Color(.25f, .95f, .88f)
                        : edges >= 2 ? new Color(.2f, .22f, .26f) : new Color(.32f, .36f, .4f) });
            }
            return list;
        }
        void Clear()
        {
            var bloomWorld = boundWorld ?? app?.View;
            foreach (var mesh in meshes.Values)
            {
                bloomWorld?.UnregisterGlowTree(mesh);
                Release(mesh);
            }
            meshes.Clear(); boundGame = null; boundWorld = null; boundEpoch = -1; seenIds.Clear();
            lastFeedback = null; lastFeedbackRevision = -1; feedbackUntil = 0;
            navigation.Bind(null); legendScroll = Vector2.zero;
        }
        static void Release(GameObject mesh)
        {
            if (!mesh) return;
            mesh.SetActive(false);
            foreach (var owner in mesh.GetComponentsInChildren<OwnedUnityResources>(true)) owner.ReleaseMeshes();
            OwnedUnityResources.Release(mesh);
        }
        // Called after WorldView.Draw/rebase; every position is taken from accepted wk/match,
        // not from a local mock drop or a client-chosen loot quantity.
        public void Draw(Game game, WorldView world)
        {
            if (game == null || world == null || !world.VisualReady || !game.SalvageWorldCurrent())
            { Clear(); return; }
            if (boundGame != game || boundWorld != world || boundGeneration != game.Generation
                || boundEpoch != game.WorldEpoch || boundMid != game.MatchMid)
            {
                Clear(); boundGame = game; boundWorld = world; boundGeneration = game.Generation;
                boundEpoch = game.WorldEpoch; boundMid = game.MatchMid;
            }
            seenIds.Clear();
            foreach (var wreck in game.Salvage.Wrecks)
            {
                seenIds.Add(wreck.Id);
                if (!meshes.TryGetValue(wreck.Id, out var mesh))
                {
                    mesh = OriginalArt.Voxels(wreck.Container ? "Source loot container" : "Source wreck crates",
                        wreck.Container ? CrateCells() : WreckCells(), wreck.Container ? .7f : .8f,
                        Vector3.zero, transform);
                    mesh.AddComponent<OwnedUnityResources>().CaptureMeshes();
                    meshes.Add(wreck.Id, mesh);
                }
                mesh.transform.position = world.Relative(wreck.Position);
                mesh.transform.Rotate(.6f * Time.unscaledDeltaTime * Mathf.Rad2Deg,
                    .9f * Time.unscaledDeltaTime * Mathf.Rad2Deg, 0, Space.Self);
                if (!wreck.Container) world.RegisterGlowTree(mesh);
            }
            var gone = new List<int>();
            foreach (var pair in meshes) if (!seenIds.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (int id in gone)
            {
                world.UnregisterGlowTree(meshes[id]);
                Release(meshes[id]);
                meshes.Remove(id);
            }
        }
        void SyncSelection(NativeHackSession session)
        {
            if (navigation.Bind(session)) legendScroll = Vector2.zero;
        }
        static Rect UI(NativeSalvageUsability.Box box) => new Rect((float)box.X, (float)box.Y,
            (float)box.Width, (float)box.Height);
        void Update()
        {
            Game game = app?.CurrentGame;
            if (game == null) return;
            var h = game.Salvage.Active;
            SyncSelection(h);
            var sv = game.Salvage;
            if (sv.OpenedRevision != seenOpened) { seenOpened = sv.OpenedRevision; Sound(game, NoticeSound.Step); }
            if (sv.ResultRevision != seenResult)
            {
                seenResult = sv.ResultRevision;
                double now = Time.realtimeSinceStartupAsDouble;
                resultUntil = now + (sv.LastResult == NativeSalvage.ResultKind.Complete
                    || sv.LastResult == NativeSalvage.ResultKind.Failed ? 3.5 : 2.2);
                if (sv.LastResult == NativeSalvage.ResultKind.Complete) { Sound(game, NoticeSound.Cap); if (sv.ResultCargoFull) bigUntil = now + 2.5; }
                else if (sv.LastResult == NativeSalvage.ResultKind.Failed) Sound(game, NoticeSound.Lost);
            }
            if (h == null) return;
            if (!game.SalvageScopeCurrent()) { game.AbortHack(); return; }
            if (!h.Sent && Time.realtimeSinceStartupAsDouble >= h.EndSeconds) game.SubmitHack();
            var k = Keyboard.current; var pad = Gamepad.current;
            if ((k?.escapeKey.wasPressedThisFrame ?? false) || (pad?.buttonEast.wasPressedThisFrame ?? false))
            { game.AbortHack(); return; }
            if ((k?.leftArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.left.wasPressedThisFrame ?? false))
                navigation.Step(-1, 0);
            if ((k?.rightArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.right.wasPressedThisFrame ?? false))
                navigation.Step(1, 0);
            if ((k?.upArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.up.wasPressedThisFrame ?? false))
                navigation.Step(0, -1);
            if ((k?.downArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.down.wasPressedThisFrame ?? false))
                navigation.Step(0, 1);
            if (!h.Sent && ((k?.spaceKey.wasPressedThisFrame ?? false)
                || (pad?.buttonSouth.wasPressedThisFrame ?? false)))
            {
                h.Clicks[navigation.Selected] = (h.Clicks[navigation.Selected] + 1) & 3;
                Sound(game, NoticeSound.Step);
            }
            // Browser: Enter submits, Escape aborts. Q stays as the earlier native submit key.
            if ((k?.enterKey.wasPressedThisFrame ?? false) || (k?.numpadEnterKey.wasPressedThisFrame ?? false)
                || (k?.qKey.wasPressedThisFrame ?? false) || (pad?.buttonNorth.wasPressedThisFrame ?? false))
                game.SubmitHack();
        }
        static GUIStyle TextStyle(GUIStyle baseStyle, string text)
        {
            GUIStyle resolved = NativeFonts.ForText(baseStyle, text);
            if (!ReferenceEquals(resolved, baseStyle))
            {
                resolved.fontSize = baseStyle.fontSize;
                resolved.normal.textColor = baseStyle.normal.textColor;
                resolved.alignment = baseStyle.alignment;
                resolved.wordWrap = baseStyle.wordWrap;
            }
            return resolved;
        }
        void Styles()
        {
            if (title != null && button != null && button.normal.background != null
                && themeRevision == NativeUiTheme.Revision) return;
            themeRevision = NativeUiTheme.Revision;
            title = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter },
                NativeFonts.Face.OxaniumExtraBold);
            title.normal.textColor = NativeUiTheme.Ink;
            muted = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true },
                NativeFonts.Face.ChakraRegular);
            muted.normal.textColor = NativeUiTheme.InkDim;
            bright = new GUIStyle(muted); bright.normal.textColor = AllyTeal;
            body = new GUIStyle(muted) { fontSize = 14 };
            body.normal.textColor = NativeUiTheme.Ink;
            tile = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
            {
                fontSize = 28,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
            }, NativeFonts.Face.OxaniumSemiBold);
            button = new GUIStyle(NativeMenuSkin.Button(false)) { richText = false, wordWrap = true };
        }
        static Color AllyTeal => NativeUiTheme.Secondary;
        static Color AccentPink => NativeUiTheme.Accent;
        static Color BorderViolet => NativeUiTheme.Border;
        static Color PanelDark => NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceMid, .90f);
        // CSS px = device px: borders and bar heights follow the HUD scale like the browser's dpr.
        static void Frame(Rect r, Color fill, Color border)
        {
            float b = Mathf.Max(1, Mathf.Round(NativeHUD.HudScale));
            Color prev = GUI.color;
            GUI.color = border; GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = fill; GUI.DrawTexture(new Rect(r.x + b, r.y + b, r.width - 2 * b, r.height - 2 * b), Texture2D.whiteTexture);
            GUI.color = prev;
        }
        // N/E/S/W original bitmask; labels are drawn from the effective source rotation.
        static string Pipe(int bits)
        {
            switch (bits)
            {
                case 1: return "↑"; case 2: return "→"; case 4: return "↓"; case 8: return "←";
                case 5: return "│"; case 10: return "─";
                case 3: return "└"; case 6: return "┌"; case 9: return "┘"; case 12: return "┐";
                case 7: return "├"; case 11: return "┴"; case 13: return "┤"; case 14: return "┬";
                case 15: return "┼"; default: return "·";
            }
        }
        // Browser centerMsg(title, detail) and bigNote("Cargo hold full").
        void DrawResult(Game game)
        {
            var sv = game.Salvage; double now = Time.realtimeSinceStartupAsDouble;
            if (now < resultUntil && sv.ResultTitle != null)
            {
                float y = Screen.height * .3f;
                Frame(new Rect(Screen.width * .5f - 280, y, 560, 70),
                    PanelDark, BorderViolet);
                int fs = title.fontSize; title.fontSize = 20;
                GUI.Label(new Rect(Screen.width * .5f - 270, y + 4, 540, 30), sv.ResultTitle, TextStyle(title, sv.ResultTitle));
                title.fontSize = fs;
                var c = body.alignment; body.alignment = TextAnchor.MiddleCenter;
                GUI.Label(new Rect(Screen.width * .5f - 270, y + 36, 540, 28), sv.ResultDetail, TextStyle(body, sv.ResultDetail));
                body.alignment = c;
            }
            if (now < bigUntil)
            {
                int fs = title.fontSize; title.fontSize = 34;
                GUI.Label(new Rect(0, Screen.height * .2f, Screen.width, 50), "Cargo hold full", title);
                title.fontSize = fs;
            }
        }
        void OnGUI()
        {
            Game game = app?.CurrentGame;
            if (game == null || !game.SalvageSupported) return;
            Styles();
            var h = game.Salvage.Active;
            if (h == null)
            {
                if (app.IsOverlayOpen || !game.SalvageScopeCurrent()) return;
                SyncSelection(null);
                DrawResult(game);
                string hint = null;
                if (game.Sector == "haven" && game.LocalAlive && game.Fishing != null)
                {
                    if (game.Fishing.OfferedTag.HasValue)
                    {
                        bool kept = game.Fishing.LastCatch?["kept"]?.Type == Newtonsoft.Json.Linq.JTokenType.Boolean
                            && (bool)game.Fishing.LastCatch["kept"];
                        hint = app.CockpitKey("hack") + " · Tag and release"
                            + (kept ? " · Already in hold" : " · Hold full");
                    }
                    else if (game.Fishing.PocketTag.HasValue)
                        hint = app.CockpitKey("hack") + " · Share pocket with Haven";
                }
                if (hint == null)
                {
                    var target = game.SalvageTarget();
                    if (target != null)
                    {
                        double d = (target.Position - game.Predictor.State.Position).Length;
                        hint = target.Own ? "Fly through your wreck to recover your cargo"
                            : d <= 45 ? app.CockpitKey("hack") + " · Hack " + (target.Container ? "container" : "wreck")
                                + " (" + target.Items + " items)"
                            : (target.Container ? "Container" : "Wreck") + " · get within 45 m to hack";
                    }
                }
                if (game.Salvage.FeedbackRevision != lastFeedbackRevision)
                { lastFeedbackRevision = game.Salvage.FeedbackRevision; lastFeedback = game.Salvage.Feedback;
                  feedbackUntil = Time.realtimeSinceStartupAsDouble + 3.5; }
                string feedback = Time.realtimeSinceStartupAsDouble < feedbackUntil ? lastFeedback : null;
                if (hint == null && feedback == null) return;
                bool cockpit = app != null && app.View != null && app.View.Cockpit;
                float s = NativeHUD.HudScale;
                float radarRy = Mathf.Min(78f * s, Screen.width * .09f) * .6f; // NativeHUD.Radar: rad*0.6 at cy=0.62*h
                float boxH = feedback == null ? 34 : 58;
                float boxW = Mathf.Min(480f, Mathf.Max(200f, Screen.width - 24f));
                float y = cockpit
                    ? Mathf.Max(Screen.height * .62f + radarRy + 4f * s,
                        Mathf.Min(Screen.height * .62f + radarRy + 12f * s, Screen.height - boxH - 28f * s))
                    : Screen.height * .62f; // Live #hackhint: top 62%, centred (below cockpit radar).
                Frame(new Rect(Screen.width * .5f - boxW * .5f, y, boxW, boxH),
                    NativeUiTheme.WithAlpha(NativeUiTheme.InputBg, .82f), AccentPink);
                if (hint != null) GUI.Label(new Rect(Screen.width * .5f - boxW * .5f + 8f, y + 6, boxW - 16f, 22), hint, TextStyle(body, hint));
                if (feedback != null) GUI.Label(new Rect(Screen.width * .5f - boxW * .5f + 8f,
                    y + (hint == null ? 6 : 29), boxW - 16f, 23), feedback, TextStyle(bright, feedback));
                return;
            }
            if (!game.SalvageScopeCurrent()) return;
            SyncSelection(h); // OnGUI can run before Update after an accepted new puzzle.
            var p = h.Puzzle;
            if (!NativeSalvageUsability.TryLayout(Screen.width, Screen.height, p.Width, p.Height, out var layout))
            {
                // An unusably tiny screen must still expose Abort through Escape/B.
                const string tooSmall = "Hack window too small · Escape / B to abort";
                GUI.Label(new Rect(8, 8, Mathf.Max(0, Screen.width - 16), 48), tooSmall, TextStyle(body, tooSmall));
                return;
            }
            Frame(UI(layout.Panel), PanelDark, BorderViolet);
            int[] powered = p.Powered(h.Clicks, out var seen);
            var on = new HashSet<int>(powered);
            var headerRect = UI(layout.Header);
            float barH = Mathf.Max(3f, Mathf.Round(6f * NativeHUD.HudScale)); // Live .hkbar height 6px.
            float titleH = Mathf.Min(30f, headerRect.height * .52f);
            float headerFont = title.fontSize;
            title.fontSize = layout.Panel.Width < 400 ? 18 : 26;
            string titleText = p.Width == 6 ? "Hack container" : "Hack wreck";
            GUI.Label(new Rect(headerRect.x, headerRect.y, headerRect.width, titleH),
                titleText, TextStyle(title, titleText));
            title.fontSize = (int)headerFont;
            double left = Math.Max(0, h.EndSeconds - Time.realtimeSinceStartupAsDouble);
            int mutedFont = muted.fontSize;
            var prevMutedAlign = muted.alignment;
            bool prevMutedWrap = muted.wordWrap;
            muted.fontSize = layout.Header.Width < 420 ? 11 : 13;
            muted.alignment = TextAnchor.MiddleCenter;
            muted.wordWrap = false;
            string subtitle = Math.Ceiling(left) + " s left · " + powered.Length + " / " + p.Nodes.Length + " nodes powered";
            float statusH = Mathf.Max(14f, headerRect.height - titleH - barH - 2f);
            GUI.Label(new Rect(headerRect.x, headerRect.y + titleH, headerRect.width, statusH),
                subtitle, TextStyle(muted, subtitle));
            muted.fontSize = mutedFont;
            muted.alignment = prevMutedAlign;
            muted.wordWrap = prevMutedWrap;
            {
                float frac = h.TotalSeconds > 0 ? (float)Math.Min(1, left / h.TotalSeconds) : 0;
                Color prev = GUI.color;
                GUI.color = NativeUiTheme.SurfaceCard;
                GUI.DrawTexture(new Rect(headerRect.x, headerRect.yMax - barH, headerRect.width, barH), Texture2D.whiteTexture);
                GUI.color = AccentPink;
                GUI.DrawTexture(new Rect(headerRect.x, headerRect.yMax - barH, headerRect.width * frac, barH), Texture2D.whiteTexture);
                GUI.color = prev;
            }
            float bodyTop = headerRect.yMax + 8f;
            float bodyBottom = (float)Math.Min(layout.Submit.Y, layout.Abort.Y) - 8f;
            var area = new Rect(headerRect.x, bodyTop, headerRect.width, Mathf.Max(48f, bodyBottom - bodyTop));
            float tileGap = Mathf.Max(3f, Mathf.Round(3f * NativeHUD.HudScale));
            float maxTileW = (area.width - (p.Width - 1) * tileGap) / p.Width;
            float maxTileH = (area.height - (p.Height - 1) * tileGap) / p.Height;
            float tileSize = Mathf.Max(12f, Mathf.Floor(Mathf.Min(maxTileW, maxTileH)));
            float gridW = tileSize * p.Width + tileGap * (p.Width - 1);
            float gridH = tileSize * p.Height + tileGap * (p.Height - 1);
            float viewW = area.width;
            float viewH = Mathf.Max(area.height, gridH);
            float gridX = Mathf.Max(0f, (viewW - gridW) * .5f);
            float gridY = Mathf.Max(0f, (viewH - gridH) * .5f);
            bool pointerInGrid = area.Contains(Event.current.mousePosition);
            int oldFontSize = tile.fontSize;
            tile.fontSize = (int)Math.Max(11, Math.Min(36, tileSize * .48));
            GUISkin prevSkin = GUI.skin;
            GUI.skin = NativeMenuSkin.Skin;
            try
            {
                legendScroll = GUI.BeginScrollView(area, legendScroll,
                    new Rect(0, 0, viewW, viewH));
                legendScroll.x = 0f;
                for (int i = 0; i < h.Clicks.Length; i++)
                {
                    int index = Array.IndexOf(p.Nodes, i);
                    int eff = NativeHackPuzzle.Rotate(p.Mask[i], p.Rotation[i] + h.Clicks[i]);
                    int col = i % p.Width, row = i / p.Width;
                    var r = new Rect(gridX + col * (tileSize + tileGap),
                        gridY + row * (tileSize + tileGap), tileSize, tileSize);
                    Frame(r, NativeUiTheme.SurfaceMid,
                        pointerInGrid && r.Contains(Event.current.mousePosition) ? AccentPink : BorderViolet);
                    // Browser SVG: arms from centre, hub, source arrow, numbered node disc.
                    Color pc = seen[i] ? AllyTeal : NativeUiTheme.Border;
                    Color prevC = GUI.color; GUI.color = pc;
                    float cx = r.center.x, cy = r.center.y, t = Mathf.Max(3, r.width * .15f), a = r.width * .5f;
                    Texture2D wt = Texture2D.whiteTexture;
                    if ((eff & 1) != 0) GUI.DrawTexture(new Rect(cx - t / 2, r.y, t, a), wt);
                    if ((eff & 4) != 0) GUI.DrawTexture(new Rect(cx - t / 2, cy, t, a), wt);
                    if ((eff & 8) != 0) GUI.DrawTexture(new Rect(r.x, cy - t / 2, a, t), wt);
                    if ((eff & 2) != 0) GUI.DrawTexture(new Rect(cx, cy - t / 2, a, t), wt);
                    GUI.DrawTexture(new Rect(cx - t * .6f, cy - t * .6f, t * 1.2f, t * 1.2f), wt);
                    if (i == p.Source)
                    { GUI.color = AccentPink; GUI.DrawTexture(new Rect(r.x, cy - t, t, t * 2), wt); }
                    if (index >= 0)
                    {
                        bool lit = on.Contains(index);
                        float d = r.width * .5f;
                        GUI.color = lit ? AllyTeal : (NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
                            ? new Color(0x7a / 255f, 0x5a / 255f, 0xa8 / 255f)
                            : Color.Lerp(NativeUiTheme.Border, NativeUiTheme.AccentSoft, .35f));
                        GUI.DrawTexture(new Rect(cx - d / 2 - 1, cy - d / 2 - 1, d + 2, d + 2), wt);
                        GUI.color = lit ? AllyTeal : NativeUiTheme.SurfaceCard;
                        GUI.DrawTexture(new Rect(cx - d / 2, cy - d / 2, d, d), wt);
                        GUI.color = prevC;
                        tile.normal.textColor = lit ? NativeUiTheme.InputBg : NativeUiTheme.Ink;
                        tile.fontSize = (int)Math.Max(9, d * .7f);
                        GUI.Label(new Rect(cx - d / 2, cy - d / 2, d, d), (index + 1).ToString(), tile);
                        tile.fontSize = (int)Math.Max(11, Math.Min(36, tileSize * .48));
                    }
                    GUI.color = prevC;
                    if (GUI.Button(r, new GUIContent("", "Tile " + (i + 1)), GUIStyle.none) && !h.Sent)
                    { navigation.Choose(i); h.Clicks[i] = (h.Clicks[i] + 1) & 3; Sound(game, NoticeSound.Step); }
                    // Keyboard/D-pad selection must be visible independent of powered-node tint.
                    if (navigation.Selected == i)
                    {
                        Color previous = GUI.color;
                        GUI.color = NativeUiTheme.Gold;
                        GUI.DrawTexture(new Rect(r.x, r.y, r.width, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(r.x, r.yMax - 2, r.width, 2), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(r.x, r.y, 2, r.height), Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(r.xMax - 2, r.y, 2, r.height), Texture2D.whiteTexture);
                        GUI.color = previous;
                    }
                }
                GUI.EndScrollView();
            }
            finally { GUI.skin = prevSkin; }
            tile.fontSize = oldFontSize;
            string submitText = h.Sent ? "SENT" : "EXTRACT · ENTER / Y";
            if (GUI.Button(UI(layout.Submit), submitText, TextStyle(button, submitText))
                && !h.Sent) game.SubmitHack();
            const string abortText = "ABORT · ESC / B";
            if (GUI.Button(UI(layout.Abort), abortText, TextStyle(button, abortText))) game.AbortHack();
        }
        void OnDestroy() { Clear(); }
    }
}
