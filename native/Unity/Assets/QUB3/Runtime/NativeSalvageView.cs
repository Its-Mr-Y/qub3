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
        long boundEpoch = -1;
        int boundGeneration = -1, boundMid = -1;
        GUIStyle title, tile, muted, bright, body, button;
        int selected;
        string lastFeedback;
        long lastFeedbackRevision = -1;
        double feedbackUntil;
        public bool Open => app != null && app.CurrentGame != null
            && app.CurrentGame.Salvage.Active != null && app.CurrentGame.SalvageScopeCurrent();
        public void Attach(NativeApp owner) { app = owner; }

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
            foreach (var mesh in meshes.Values) Release(mesh);
            meshes.Clear(); boundGame = null; boundEpoch = -1; seenIds.Clear();
            lastFeedback = null; lastFeedbackRevision = -1; feedbackUntil = 0;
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
            if (boundGame != game || boundGeneration != game.Generation || boundEpoch != game.WorldEpoch
                || boundMid != game.MatchMid)
            {
                Clear(); boundGame = game; boundGeneration = game.Generation;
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
            }
            var gone = new List<int>();
            foreach (var pair in meshes) if (!seenIds.Contains(pair.Key)) gone.Add(pair.Key);
            foreach (int id in gone) { Release(meshes[id]); meshes.Remove(id); }
        }
        void Update()
        {
            Game game = app?.CurrentGame;
            if (game == null) return;
            var h = game.Salvage.Active;
            if (h == null) { selected = 0; return; }
            if (!game.SalvageScopeCurrent()) { game.AbortHack(); return; }
            if (!h.Sent && Time.realtimeSinceStartupAsDouble >= h.EndSeconds) game.SubmitHack();
            var k = Keyboard.current; var pad = Gamepad.current;
            if ((k?.escapeKey.wasPressedThisFrame ?? false) || (pad?.buttonEast.wasPressedThisFrame ?? false))
            { game.AbortHack(); return; }
            if ((k?.leftArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.left.wasPressedThisFrame ?? false))
                selected = (selected + h.Clicks.Length - 1) % h.Clicks.Length;
            if ((k?.rightArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.right.wasPressedThisFrame ?? false))
                selected = (selected + 1) % h.Clicks.Length;
            if ((k?.upArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.up.wasPressedThisFrame ?? false))
                selected = (selected + h.Clicks.Length - h.Puzzle.Width) % h.Clicks.Length;
            if ((k?.downArrowKey.wasPressedThisFrame ?? false) || (pad?.dpad.down.wasPressedThisFrame ?? false))
                selected = (selected + h.Puzzle.Width) % h.Clicks.Length;
            if (!h.Sent && ((k?.enterKey.wasPressedThisFrame ?? false)
                || (k?.spaceKey.wasPressedThisFrame ?? false) || (pad?.buttonSouth.wasPressedThisFrame ?? false)))
                h.Clicks[selected] = (h.Clicks[selected] + 1) & 3;
            if ((k?.qKey.wasPressedThisFrame ?? false) || (pad?.buttonNorth.wasPressedThisFrame ?? false))
                game.SubmitHack();
        }
        void Styles()
        {
            if (title != null) return;
            title = NativeFonts.Apply(new GUIStyle(GUI.skin.label) { fontSize = 24, alignment = TextAnchor.MiddleCenter },
                NativeFonts.Face.OxaniumExtraBold);
            title.normal.textColor = Color.white;
            muted = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true };
            muted.normal.textColor = new Color(.58f, .64f, .69f);
            bright = new GUIStyle(muted); bright.normal.textColor = new Color(.24f, .91f, .82f);
            body = new GUIStyle(muted) { fontSize = 14 };
            body.normal.textColor = Color.white;
            tile = NativeFonts.Apply(new GUIStyle(GUI.skin.button) { fontSize = 28, alignment = TextAnchor.MiddleCenter },
                NativeFonts.Face.OxaniumSemiBold);
            button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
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
        void OnGUI()
        {
            Game game = app?.CurrentGame;
            if (game == null || !game.SalvageSupported) return;
            Styles();
            var h = game.Salvage.Active;
            if (h == null)
            {
                if (app.IsOverlayOpen || !game.SalvageScopeCurrent()) return;
                var target = game.SalvageTarget();
                string hint = null;
                if (target != null)
                {
                    double d = (target.Position - game.Predictor.State.Position).Length;
                    hint = target.Own ? "Fly through your wreck to recover your cargo"
                        : d <= 45 ? "H / D-pad Down · Hack " + (target.Container ? "container" : "wreck")
                            + " (" + target.Items + " items)"
                        : (target.Container ? "Container" : "Wreck") + " · get within 45 m to hack";
                }
                if (game.Salvage.FeedbackRevision != lastFeedbackRevision)
                { lastFeedbackRevision = game.Salvage.FeedbackRevision; lastFeedback = game.Salvage.Feedback;
                  feedbackUntil = Time.realtimeSinceStartupAsDouble + 3.5; }
                string feedback = Time.realtimeSinceStartupAsDouble < feedbackUntil ? lastFeedback : null;
                if (hint == null && feedback == null) return;
                float y = Screen.height - 142;
                GUI.Box(new Rect(Screen.width * .5f - 240, y, 480, feedback == null ? 34 : 58), GUIContent.none);
                if (hint != null) GUI.Label(new Rect(Screen.width * .5f - 232, y + 6, 464, 22), hint, body);
                if (feedback != null) GUI.Label(new Rect(Screen.width * .5f - 232,
                    y + (hint == null ? 6 : 29), 464, 23), feedback, bright);
                return;
            }
            if (!game.SalvageScopeCurrent()) return;
            var p = h.Puzzle;
            float width = 630, height = Mathf.Min(Screen.height - 16, 590);
            float x0 = Mathf.Max(8, (Screen.width - width) / 2), y0 = Mathf.Max(8, (Screen.height - height) / 2);
            GUI.Box(new Rect(x0, y0, width, height), GUIContent.none);
            GUI.Label(new Rect(x0 + 12, y0 + 12, width - 24, 31),
                h.Puzzle.Width == 6 ? "Hack container" : "Hack wreck", title);
            double left = Math.Max(0, h.EndSeconds - Time.realtimeSinceStartupAsDouble);
            GUI.Label(new Rect(x0 + 22, y0 + 51, width - 44, 22),
                Math.Ceiling(left) + " s left · Route power from the left edge to the data nodes", body);
            int[] powered = p.Powered(h.Clicks, out var seen);
            var on = new HashSet<int>(powered);
            float size = p.Width == 6 ? 45 : 49;
            float gx = x0 + 24, gy = y0 + 86;
            for (int i = 0; i < h.Clicks.Length; i++)
            {
                int index = Array.IndexOf(p.Nodes, i);
                string caption = Pipe(NativeHackPuzzle.Rotate(p.Mask[i], p.Rotation[i] + h.Clicks[i]));
                if (i == p.Source) caption = "◀" + caption;
                if (index >= 0) caption += (index + 1).ToString();
                var r = new Rect(gx + (i % p.Width) * (size + 2), gy + (i / p.Width) * (size + 2), size, size);
                tile.normal.textColor = seen[i] ? new Color(.24f, .91f, .82f) : Color.white;
                if (GUI.Button(r, caption, tile) && !h.Sent)
                { selected = i; h.Clicks[i] = (h.Clicks[i] + 1) & 3; }
            }
            float lx = x0 + 24 + 6 * 49 + 6;
            GUI.Label(new Rect(lx, gy, 250, 20), "DATA NODES", body);
            for (int i = 0; i < p.Nodes.Length; i++)
            {
                var parts = new List<string>();
                for (int j = 0; j < h.Items.Length; j++) if (j % p.Nodes.Length == i)
                    parts.Add(h.Quantities[j] + " " + ((string)StationUI.Catalog?["NAMES2"]?[h.Items[j]]
                        ?? (string)StationUI.Catalog?["CRAFT"]?[h.Items[j]]?["name"] ?? h.Items[j]));
                GUI.Label(new Rect(lx, gy + 24 + i * 44, 268, 44),
                    (i + 1) + " · " + string.Join(" + ", parts), on.Contains(i) ? bright : muted);
            }
            float fy = y0 + height - 58;
            if (GUI.Button(new Rect(x0 + 28, fy, 265, 40), h.Sent ? "ANSWER SENT" : "SUBMIT · Q / Y", button)
                && !h.Sent) game.SubmitHack();
            if (GUI.Button(new Rect(x0 + 333, fy, 265, 40), "ABORT · ESC / B", button)) game.AbortHack();
        }
        void OnDestroy() { Clear(); }
    }
}
