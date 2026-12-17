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

        // Upgraded v33 salvage canister: larger, grounded armored crate/canister with muted hazard trim
        // and tiny status indicators instead of a tiny glowing orange blob.
        static List<OriginalArt.Cell> WreckCells()
        {
            var list = new List<OriginalArt.Cell>();
            Color bodyDark = new Color(.22f, .25f, .30f);
            Color bodyMid = new Color(.31f, .35f, .41f);
            Color ribMetal = new Color(.16f, .18f, .22f);
            Color hazardMuted = new Color(.68f, .46f, .16f);
            Color statusDim = new Color(.30f, .78f, .72f);
            for (int x = -3; x <= 3; x++)
            for (int y = -2; y <= 2; y++)
            for (int z = -2; z <= 2; z++)
            {
                // Chamfered armored canister silhouette (cut far corners).
                bool cornerY = (y == -2 || y == 2);
                bool cornerZ = (z == -2 || z == 2);
                if (cornerY && cornerZ) continue;
                bool capEnd = (x == -3 || x == 3);
                if (capEnd && (cornerY || cornerZ)) continue;
                bool isRib = (x == -2 || x == 2);
                bool isLed = (x == 0 && y == 2 && z == 0) || (x == 0 && y == -2 && z == 0);
                bool isHazard = (x == -1 || x == 1) && (y == 2 || y == -2) && z == 0;
                Color col = isLed ? statusDim
                    : isHazard ? hazardMuted
                    : capEnd ? ribMetal
                    : isRib ? bodyDark
                    : bodyMid;
                list.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Glow = isLed, Color = col });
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
        public static Color RarityColor(string rarity)
        {
            switch ((rarity ?? "common").ToLowerInvariant())
            {
                case "uncommon": return new Color(.27f, .91f, .54f);
                case "rare": return new Color(.30f, .65f, 1.00f);
                case "exotic": return new Color(.78f, .49f, 1.00f);
                case "legendary":
                case "ascended": return new Color(1.00f, .82f, .32f);
                case "unique": return new Color(1.00f, .47f, .28f);
                default: return new Color(.74f, .80f, .88f);
            }
        }
        static void RarityBeamMetrics(string rarity, out float height, out float radius, out float alpha)
        {
            switch ((rarity ?? "common").ToLowerInvariant())
            {
                case "uncommon": height = 22f; radius = .32f; alpha = .24f; break;
                case "rare": height = 34f; radius = .42f; alpha = .34f; break;
                case "exotic": height = 46f; radius = .52f; alpha = .44f; break;
                case "legendary":
                case "ascended": height = 64f; radius = .66f; alpha = .56f; break;
                case "unique": height = 74f; radius = .74f; alpha = .64f; break;
                default: height = 16f; radius = .26f; alpha = .18f; break;
            }
        }
        static List<OriginalArt.Cell> DropWeaponCells(string family, string slot, Color col)
        {
            var list = new List<OriginalArt.Cell>();
            Action<int, int, int> add = (x, y, z) => list.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Color = col });
            string key = ((family ?? slot) ?? "laser").ToLowerInvariant();
            if (key == "gatling")
            {
                // Multi-barrel rotary minigun with rear ammo drum.
                for (int z = -4; z <= 0; z++) for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) add(x, y, z);
                for (int z = 1; z <= 6; z++) { add(0, 1, z); add(1, 0, z); add(-1, 0, z); add(0, -1, z); }
                add(0, 0, 5); add(0, 0, 2);
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 0; y++) add(x, y, -2);
            }
            else if (key == "flak")
            {
                // Wide-bore heavy scattergun / shotgun silhouette.
                for (int z = -5; z <= -2; z++) { add(0, -1, z); add(0, 0, z); }
                for (int z = -1; z <= 5; z++) for (int x = -1; x <= 1; x++) { add(x, 0, z); add(x, 1, z); }
                for (int z = 1; z <= 3; z++) add(0, -1, z);
                add(-2, 1, 5); add(2, 1, 5);
            }
            else if (key == "rocket")
            {
                // 4-tube square rocket pod.
                for (int z = -3; z <= 4; z++)
                for (int x = -2; x <= 2; x++)
                for (int y = -2; y <= 2; y++)
                    if (Mathf.Abs(x) == 1 && Mathf.Abs(y) == 1 || (z >= -2 && z <= 2 && (Mathf.Abs(x) <= 1 || Mathf.Abs(y) <= 1)))
                        add(x, y, z);
            }
            else if (key == "mag")
            {
                // Long twin-rail electromagnetic railgun.
                for (int z = -4; z <= 0; z++) for (int x = -1; x <= 1; x++) add(x, 0, z);
                for (int z = 1; z <= 7; z++) { add(-1, 0, z); add(1, 0, z); if (z % 2 == 0) add(0, 1, z); }
            }
            else if (key == "plasma")
            {
                // Wide-dish plasma mortar.
                for (int z = -3; z <= 1; z++) for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) add(x, y, z);
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
                    if (Mathf.Abs(x) + Mathf.Abs(y) <= 3 && (Mathf.Abs(x) == 2 || Mathf.Abs(y) == 2)) add(x, y, 3);
            }
            else if (key == "arc")
            {
                // Twin-prong Tesla arc emitter.
                for (int z = -3; z <= 0; z++) for (int x = -1; x <= 1; x++) add(x, 0, z);
                for (int z = 1; z <= 5; z++) { add(-2, 0, z); add(2, 0, z); }
                add(-1, 0, 1); add(1, 0, 1); add(0, 1, 2); add(0, -1, 2);
            }
            else if (key == "kinetic")
            {
                // Twin-barrel autocannon.
                for (int z = -4; z <= 1; z++) for (int x = -1; x <= 1; x++) add(x, 0, z);
                for (int z = 2; z <= 6; z++) { add(-1, 0, z); add(1, 0, z); }
                add(0, 1, -1); add(0, 1, 0);
            }
            else if (key == "medbeam")
            {
                // Cross-emitter repair beam projector.
                for (int z = -3; z <= 2; z++) add(0, 0, z);
                for (int i = -2; i <= 2; i++) { add(i, 0, 2); add(0, i, 2); }
            }
            else if (key == "shield")
            {
                // Hexagonal shield generator core.
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
                    if (Mathf.Abs(x) + Mathf.Abs(y) <= 3) { add(x, y, 0); if (Mathf.Abs(x) <= 1 && Mathf.Abs(y) <= 1) add(x, y, 1); }
            }
            else if (key == "thruster")
            {
                // Flared bell thruster nozzle.
                for (int z = -2; z <= 2; z++) for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) add(x, y, z);
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++)
                    if (Mathf.Abs(x) == 2 || Mathf.Abs(y) == 2) add(x, y, -3);
            }
            else if (key == "utility")
            {
                // Diamond sensor/utility core.
                for (int x = -2; x <= 2; x++) for (int y = -2; y <= 2; y++) for (int z = -2; z <= 2; z++)
                    if (Mathf.Abs(x) + Mathf.Abs(y) + Mathf.Abs(z) <= 2) add(x, y, z);
            }
            else
            {
                // Sleek pulse laser cannon (default weapon).
                for (int z = -4; z <= 5; z++) add(0, 0, z);
                for (int z = -2; z <= 2; z++) { add(0, 1, z); add(-1, 0, z); add(1, 0, z); }
                add(0, -1, -2); add(0, -1, -1);
            }
            return list;
        }
        static GameObject BuildFloatingDrop(NativeWreck drop, Transform parent)
        {
            Color col = RarityColor(drop.Rarity);
            var root = new GameObject("FloatingDrop_" + drop.Id);
            root.transform.SetParent(parent, false);

            var cells = DropWeaponCells(drop.WeaponFamily, drop.Slot, col);
            var model = OriginalArt.Voxels("DropModel", cells, .55f, Vector3.zero, root.transform);
            // Apply translucent rarity-glowing material so the 3D weapon silhouette is see-through in space.
            Shader transShader = Shader.Find("QUB3/CreatureTransparent") ?? Shader.Find("Sprites/Default");
            Material transMat = new Material(transShader);
            Color tint = new Color(col.r, col.g, col.b, .64f);
            if (transMat.HasProperty("_Color")) transMat.SetColor("_Color", tint);
            if (transMat.HasProperty("_Unlit")) transMat.SetFloat("_Unlit", 1f);
            if (transMat.HasProperty("_Cull")) transMat.SetFloat("_Cull", 0f);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                r.sharedMaterial = transMat;

            // Vertical rarity-colored translucent light beam (does not spin with the weapon model).
            RarityBeamMetrics(drop.Rarity, out float beamH, out float beamR, out float beamA);
            var beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beam.name = "RarityBeam";
            beam.transform.SetParent(root.transform, false);
            var colComp = beam.GetComponent<Collider>();
            if (colComp) Destroy(colComp);
            beam.transform.localPosition = new Vector3(0f, beamH * .45f, 0f);
            beam.transform.localScale = new Vector3(beamR, beamH * .5f, beamR);
            Material beamMat = new Material(transShader);
            if (beamMat.HasProperty("_Color")) beamMat.SetColor("_Color", new Color(col.r, col.g, col.b, beamA));
            if (beamMat.HasProperty("_Unlit")) beamMat.SetFloat("_Unlit", 1f);
            if (beamMat.HasProperty("_Cull")) beamMat.SetFloat("_Cull", 0f);
            var br = beam.GetComponent<Renderer>();
            if (br)
            {
                br.sharedMaterial = beamMat;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                br.receiveShadows = false;
            }
            var owned = root.AddComponent<OwnedUnityResources>();
            owned.CaptureMeshes();
            owned.Track(transMat);
            owned.Track(beamMat);
            return root;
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
                    if (wreck.Drop)
                    {
                        mesh = BuildFloatingDrop(wreck, transform);
                    }
                    else
                    {
                        mesh = OriginalArt.Voxels(wreck.Container ? "Source loot container" : "Source salvage canister",
                            wreck.Container ? CrateCells() : WreckCells(), wreck.Container ? .82f : 1.05f,
                            Vector3.zero, transform);
                        mesh.AddComponent<OwnedUnityResources>().CaptureMeshes();
                    }
                    meshes.Add(wreck.Id, mesh);
                }
                Vector3 rel = world.Relative(wreck.Position);
                if (wreck.Drop)
                {
                    float bob = Mathf.Sin(Time.unscaledTime * 2.1f + wreck.Id * 1.3f) * .65f;
                    mesh.transform.position = rel + new Vector3(0f, bob, 0f);
                    var modelTf = mesh.transform.Find("DropModel");
                    if (modelTf != null)
                        modelTf.Rotate(0f, 38f * Time.unscaledDeltaTime, 0f, Space.Self);
                }
                else
                {
                    mesh.transform.position = rel;
                    mesh.transform.Rotate(.22f * Time.unscaledDeltaTime * Mathf.Rad2Deg,
                        .34f * Time.unscaledDeltaTime * Mathf.Rad2Deg, 0, Space.Self);
                }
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
                        if (target.Drop)
                        {
                            string dropLabel = string.IsNullOrEmpty(target.DropName) ? "Loot Drop" : target.DropName;
                            hint = d <= 45
                                ? app.CockpitKey("hack") + " · Collect " + dropLabel
                                : dropLabel + " · get within 45 m to collect";
                        }
                        else
                        {
                            hint = target.Own ? "Fly through your wreck to recover your cargo"
                                : d <= 45 ? app.CockpitKey("hack") + " · Hack " + (target.Container ? "container" : "canister")
                                    + " (" + target.Items + " items)"
                                : (target.Container ? "Container" : "Canister") + " · get within 45 m to hack";
                        }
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
