using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Offscreen native text/geometry renderer. Not an IMGUI screen capture or browser canvas.
    // Attach to the app's GO and call Initialize(app); CockpitView owns projector meshes/camera.
    public sealed class CockpitInstruments : MonoBehaviour
    {
        public const int Width = 768;
        public static readonly string[] ScreenIds =
        {
            "quest",
            "nav",
            "flight",
            "cargo",
            "abilities",
        };
        public static readonly int[] ScreenHeights = { 351, 351, 479, 351, 351 };
        public Texture[] Screens { get; private set; } = Array.Empty<Texture>();
        public const int ScreenLayer = 29; // must be reserved from the flight camera (see README)
        const float Interval = .1f;
        static readonly Color Cyan = Hex(0x9cfce8),
            White = Hex(0xe3fff8),
            Dim = Hex(0xb3d9d4),
            Amber = Hex(0xffd49a);

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

        static Color Tint(int rgb, float opacity)
        {
            Color c = Hex(rgb);
            c.a = opacity;
            return c;
        }

        static readonly string[] Titles =
        {
            "01 / CURRENT OBJECTIVE",
            "02 / NAVIGATION",
            "03 / FLIGHT SYSTEMS",
            "04 / CARGO + TOOLS",
            "05 / SHIP ABILITIES",
        };

        sealed class Panel
        {
            public GameObject Root;
            public Camera Camera;
            public RenderTexture Target;
            public readonly List<TextMesh> Labels = new List<TextMesh>();
            public readonly List<GameObject> Shapes = new List<GameObject>();
            public readonly List<Material> OwnedMaterials = new List<Material>();
            public int Height,
                LabelIndex,
                ShapeIndex;
            public bool? Contrast;
        }

        readonly Panel[] panels = new Panel[5];
        NativeApp app;
        Font font;
        bool visible,
            initialized;
        float nextRefresh;
        Mesh quad;
        Shader flat;
        JObject catalog;

        // Chakra Petch 500 is an optional, pinned OFL asset in Resources/Cockpit;
        // missing assets and unsupported glyphs retain the builtin fallback.
        public void Initialize(NativeApp owner, Font fontOverride = null)
        {
            if (initialized)
                return;
            app = owner != null ? owner : GetComponent<NativeApp>();
            font =
                fontOverride != null
                    ? fontOverride
                    : NativeFonts.Get(NativeFonts.Face.ChakraMedium);
            if (font == null)
                throw new InvalidOperationException(
                    "Cockpit instruments require an imported or Unity builtin Font"
                );
            // Do not destroy font/material: both belong to Resources or the caller.
            flat = Shader.Find("QUB3/CockpitFlat");
            if (flat == null)
                throw new InvalidOperationException(
                    "QUB3/CockpitFlat shader missing from player build"
                );
            quad = new Mesh { name = "Cockpit shared flat quad" };
            quad.vertices = new[]
            {
                new Vector3(-.5f, -.5f),
                new Vector3(-.5f, .5f),
                new Vector3(.5f, .5f),
                new Vector3(.5f, -.5f),
            };
            quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            // Camera sits at -10 and looks +Z. These vertices face camera (-Z).
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.RecalculateBounds();
            Screens = new Texture[5];
            for (int i = 0; i < 5; i++)
            {
                int height = ScreenHeights[i];
                var p = panels[i] = new Panel { Height = height };
                p.Root = new GameObject("Cockpit projection / " + ScreenIds[i]);
                p.Root.transform.SetParent(transform, false);
                p.Root.transform.position = new Vector3(i * 1000f, -1000000f, 0);
                p.Root.layer = ScreenLayer;
                var eye = new GameObject("Offscreen eye");
                eye.transform.SetParent(p.Root.transform, false);
                eye.transform.localPosition = new Vector3(Width * .5f, height * .5f, -10);
                eye.layer = ScreenLayer;
                p.Camera = eye.AddComponent<Camera>();
                p.Camera.orthographic = true;
                p.Camera.orthographicSize = height * .5f;
                p.Camera.aspect = (float)Width / height;
                p.Camera.nearClipPlane = .1f;
                p.Camera.farClipPlane = 20;
                p.Camera.clearFlags = CameraClearFlags.SolidColor;
                p.Camera.backgroundColor = Color.clear;
                p.Camera.cullingMask = 1 << ScreenLayer;
                p.Camera.allowHDR = false;
                p.Camera.allowMSAA = false;
                p.Camera.enabled = false;
                p.Target = new RenderTexture(
                    Width,
                    height,
                    0,
                    RenderTextureFormat.ARGB32,
                    RenderTextureReadWrite.Linear
                )
                {
                    name = "QUB3 instrument " + ScreenIds[i],
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                p.Target.Create();
                p.Camera.targetTexture = p.Target;
                Screens[i] = p.Target;
                BuildGlass(p, i);
                p.Root.SetActive(false);
            }
            initialized = true;
        }

        void BuildGlass(Panel p, int index)
        {
            // Source _cockpit.js background: top .94 -> bottom .90; mostly transparent glass.
            for (int i = 0; i < 16; i++)
                StaticRect(
                    p,
                    0,
                    (p.Height * i) / 16f,
                    Width,
                    p.Height / 16f + 1,
                    Tint(0x041016, .94f - .04f * i / 15f)
                );
            for (int y = 8; y < p.Height; y += 12)
                StaticRect(p, 0, y, Width, 1, Tint(0x63eed7, .12f));
            for (int sx = 0; sx < 2; sx++)
            for (int sy = 0; sy < 2; sy++)
            {
                float x = sx == 0 ? 2 : Width - 2,
                    y = sy == 0 ? 2 : p.Height - 2;
                StaticRect(p, sx == 0 ? x : x - 44, y - 1.5f, 44, 3, Tint(0x70ffe0, .85f));
                StaticRect(p, x - 1.5f, sy == 0 ? y : y - 27, 3, 27, Tint(0x70ffe0, .85f));
            }
            StaticRect(p, 32, 62, Width - 64, 1, Tint(0x8cf0dc, .26f));
            StaticText(p, Titles[index], 32, 44, 26, Cyan);
        }

        void StaticRect(Panel p, float x, float y, float w, float h, Color color)
        {
            var obj = new GameObject("glass line");
            obj.layer = ScreenLayer;
            obj.transform.SetParent(p.Root.transform, false);
            obj.transform.localPosition = new Vector3(x + w * .5f, p.Height - y - h * .5f, 2);
            obj.transform.localScale = new Vector3(w, h, 1);
            var f = obj.AddComponent<MeshFilter>();
            f.sharedMesh = quad;
            var r = obj.AddComponent<MeshRenderer>();
            var material = new Material(flat) { name = "Cockpit glass tint" };
            material.color = color;
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sortingOrder = p.OwnedMaterials.Count;
            p.OwnedMaterials.Add(material);
        }

        void StaticText(Panel p, string value, float x, float y, int size, Color color)
        {
            var label = CreateLabel(p);
            PutLabel(p, label, value, x, y, size, color);
        }

        TextMesh CreateLabel(Panel p)
        {
            var obj = new GameObject("readout");
            obj.layer = ScreenLayer;
            obj.transform.SetParent(p.Root.transform, false);
            var mesh = obj.AddComponent<TextMesh>();
            mesh.font = font;
            mesh.fontSize = 100;
            mesh.characterSize = 1;
            mesh.anchor = TextAnchor.LowerLeft;
            mesh.alignment = TextAlignment.Left;
            mesh.richText = false;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = font.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortingOrder = 500;
            return mesh;
        }

        void PutLabel(
            Panel p,
            TextMesh label,
            string value,
            float x,
            float y,
            int size,
            Color color
        )
        {
            label.transform.localPosition = new Vector3(x, p.Height - y, 0);
            // TextMesh uses 0.1 world unit per font pixel. Panels use one world unit per canvas pixel.
            label.characterSize = size / 10f;
            label.color = color;
            string display = value ?? "—";
            Font face = NativeFonts.ForText(font, display);
            if (label.font != face)
            {
                label.font = face;
                label.GetComponent<MeshRenderer>().sharedMaterial = face.material;
            }
            label.text = display;
            label.gameObject.SetActive(true);
        }

        void Text(Panel p, string value, float x, float y, int size, Color color)
        {
            if (p.LabelIndex == p.Labels.Count)
                p.Labels.Add(CreateLabel(p));
            PutLabel(p, p.Labels[p.LabelIndex++], value, x, y, size, color);
        }

        void Rect(Panel p, float x, float y, float w, float h, Color color)
        {
            if (w <= 0 || h <= 0)
                return;
            if (p.ShapeIndex == p.Shapes.Count)
            {
                var obj = new GameObject("dynamic fill");
                obj.layer = ScreenLayer;
                obj.transform.SetParent(p.Root.transform, false);
                var f = obj.AddComponent<MeshFilter>();
                f.sharedMesh = quad;
                var r = obj.AddComponent<MeshRenderer>();
                var material = new Material(flat) { name = "Cockpit dynamic fill" };
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.sortingOrder = 200 + p.Shapes.Count;
                p.OwnedMaterials.Add(material);
                p.Shapes.Add(obj);
            }
            var shape = p.Shapes[p.ShapeIndex++];
            shape.transform.localPosition = new Vector3(x + w * .5f, p.Height - y - h * .5f, 1);
            shape.transform.localScale = new Vector3(w, h, 1);
            shape.GetComponent<MeshRenderer>().sharedMaterial.color = color;
            shape.SetActive(true);
        }

        // Conservative word-width estimator. The native font must be requested before querying
        // dynamic glyph metrics; native atlas generation is owned by Unity, not a browser canvas.
        float Measure(string value, int size)
        {
            Font face = NativeFonts.ForText(font, value);
            face.RequestCharactersInTexture(value, 100);
            float width = 0;
            foreach (char ch in value)
            {
                if (face.GetCharacterInfo(ch, out var info, 100))
                    width += info.advance * size / 100f;
                else
                    width += size * .62f;
            }
            return width;
        }

        // Share word wrapping with size selection, as the original canvas does. Like the
        // browser, an unbroken overlong word remains on one line (the RT clips at its edge).
        List<string> WrappedLines(string value, int size)
        {
            var words = (value ?? "—").Split(
                new[] { ' ', '\n', '\r', '\t' },
                StringSplitOptions.RemoveEmptyEntries
            );
            var lines = new List<string>();
            string line = "";
            foreach (string word in words)
            {
                string next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Measure(next, size) > Width - 64)
                {
                    lines.Add(line);
                    line = word;
                }
                else
                    line = next;
            }
            if (line.Length > 0)
                lines.Add(line);
            return lines;
        }

        float Wrap(Panel p, string value, float y, int size, Color color, int maxLines = 10)
        {
            var lines = WrappedLines(value, size);
            int count = Math.Min(lines.Count, maxLines);
            for (int i = 0; i < count; i++)
                Text(p, lines[i], 32, y + i * size * 1.35f, size, color);
            return y + count * size * 1.35f;
        }

        void Bar(Panel p, string label, string display, float fraction, int y, Color color)
        {
            Text(p, label, 32, y, 30, Dim);
            Text(p, display, Width - 128, y, 30, color);
            Rect(p, 32, y + 15, Width - 64, 9, Tint(0x77d3c7, .14f));
            Rect(p, 32, y + 15, (Width - 64) * Mathf.Clamp01(fraction), 9, color);
        }

        void Paint(Panel p, int id, CockpitReadouts r, CockpitFlightSample f, Game game)
        {
            p.LabelIndex = p.ShapeIndex = 0;
            int h = p.Height;
            if (id == 0)
            {
                float y = Wrap(p, r.QuestTitle, 104, 34, White, 2) + 8;
                int size = 29;
                for (; size > 20; size--)
                {
                    int lines = Math.Max(1, WrappedLines(r.QuestText, size).Count);
                    if (y + (lines - 1) * size * 1.35f < h - 52)
                        break;
                }
                Wrap(p, r.QuestText, y, size, Cyan, 20);
                Text(p, "ESC  /  STATION + JOURNAL", 32, h - 22, 22, Dim);
            }
            else if (id == 1)
            {
                Text(p, r.Sector, 32, 119, 46, White);
                Text(p, r.Tool + " / ALT " + r.Altitude, 32, 163, 29, Cyan);
                Text(
                    p,
                    f.ServerDocked ? "HUB RING / DOCKED" : "NAVIGATION DATA UNAVAILABLE",
                    32,
                    211,
                    30,
                    Cyan
                );
                Wrap(
                    p,
                    f.ServerDocked
                        ? "DOCKED · SERVER CONFIRMED"
                        : "Route and gate guidance unavailable in this protocol.",
                    254,
                    27,
                    White,
                    2
                );
                Text(p, "LINK — ms  /  ESC MENU", 32, h - 24, 25, Dim);
            }
            else if (id == 2)
            {
                Text(p, r.Speed, 32, 145, 76, White);
                Text(p, "m/s", 215, 145, 34, Dim);
                Text(p, "THR " + r.Throttle, Width - 278, 137, 35, Cyan);
                Bar(
                    p,
                    "HULL",
                    r.Hull,
                    f.HullMaximum > 0 && f.HullCurrent.HasValue
                        ? (float)((double)f.HullCurrent.Value / f.HullMaximum.Value)
                        : 0,
                    211,
                    f.HullMaximum > 0
                    && f.HullCurrent.HasValue
                    && (double)f.HullCurrent.Value / f.HullMaximum.Value < .3
                        ? Amber
                        : Cyan
                );
                Bar(
                    p,
                    "SHIELD",
                    r.Shield,
                    f.ShieldMaximum > 0 && f.ShieldCurrent.HasValue
                        ? (float)((double)f.ShieldCurrent.Value / f.ShieldMaximum.Value)
                        : 0,
                    276,
                    Cyan
                );
                Bar(
                    p,
                    f.Hub ? "BOOST / HUB"
                        : f.Cooldown > 0 ? "BOOST / RECOVER"
                        : "BOOST",
                    r.Boost,
                    f.Hub ? 1 : (float)f.Energy,
                    341,
                    Cyan
                );
                Text(p, "Y  ENGINE " + r.Engine, 32, 398, 28, f.EngineOff ? Amber : Cyan);
                Text(p, "N  GEAR " + r.Gear, Width - 310, 398, 28, f.GearDown ? Amber : Dim);
                Wrap(p, f.ServerDocked ? r.Dock : "X BRAKE  ·  V CHANGE VIEW", h - 44, 23, Dim, 2);
            }
            else if (id == 3)
            {
                Text(p, r.Hold, 32, 135, 62, White);
                Text(p, "HOLD", Width - 188, 135, 30, Dim);
                float y = 182;
                for (int i = 0; i < Math.Min(2, r.Cargo.Length); i++)
                    y = Wrap(p, r.Cargo[i], y, 30, Cyan, 1) + 3;
                if (r.Cargo.Length == 0)
                    Text(p, r.CargoSummary, 32, y, 30, Dim);
                Wrap(p, r.WeaponSummary, h - 85, 29, White, 2);
                Text(p, "TOOLS / " + r.Skill, 32, h - 22, 25, Dim);
            }
            else
            {
                // _cockpit.js abilities: exactly three 74px rows at 78+82*i.
                // The key text, name, status and recovered (NOT remaining) bar are
                // read-only projections of accepted SkillPresentation timers.
                for (int i = 0; i < 3; i++)
                {
                    int y = 78 + i * 82;
                    Rect(p, 24, y, Width - 48, 74, Tint(0x328278, .13f));
                    Rect(p, 24, y, Width - 48, 1, Tint(0x82f0d7, .25f));
                    Rect(p, 24, y + 73, Width - 48, 1, Tint(0x82f0d7, .25f));
                    Rect(p, 24, y, 1, 74, Tint(0x82f0d7, .25f));
                    Rect(p, Width - 25, y, 1, 74, Tint(0x82f0d7, .25f));
                    SkillPresentation.Card card =
                        game != null && f.Playing ? game.Skills.Get(i) : null;
                    bool enabled = game != null && game.SkillRequestsSupported;
                    string key = enabled
                        ? (
                            i == 0 ? "F / Y"
                            : i == 1 ? "R / UP"
                            : "C / LEFT"
                        )
                        : "—";
                    string state = card?.State ?? "UNKNOWN";
                    // Browser colors: READY cyan, ACTIVE white, COOLDOWN amber.
                    // Unknown and destroyed are native-only, and must never appear ready.
                    Color color =
                        state == "READY" ? Cyan
                        : state == "ACTIVE" ? White
                        : Amber;
                    Text(
                        p,
                        key,
                        44,
                        y + 43,
                        Mathf.Min(40, Mathf.FloorToInt(4000f / Mathf.Max(1f, Measure(key, 40)))),
                        color
                    );
                    Text(p, card?.Skill.Name ?? "UNKNOWN", 150, y + 29, 35, White);
                    string status =
                        card == null ? "UNKNOWN"
                        : card.Remaining > 0 ? card.Countdown + " · " + state
                        : state;
                    Text(p, enabled ? status : "READ ONLY · " + status, 150, y + 54, 24, color);
                    Rect(p, 44, y + 63, Width - 88, 5, Tint(0x8cf0dc, .15f));
                    if (card?.Fill.HasValue == true)
                        Rect(p, 44, y + 63, (Width - 88) * (1f - (float)card.Fill.Value), 5, color);
                }
                Text(p, "KEYS / CONTROLLER BINDINGS", 32, h - 16, 22, Dim);
            }
            for (int i = p.LabelIndex; i < p.Labels.Count; i++)
                p.Labels[i].gameObject.SetActive(false);
            for (int i = p.ShapeIndex; i < p.Shapes.Count; i++)
                p.Shapes[i].SetActive(false);
            p.Camera.Render();
        }

        public void SetVisible(bool active)
        {
            if (!initialized)
                throw new InvalidOperationException("Initialize before SetVisible");
            if (visible == active)
                return;
            visible = active;
            foreach (var p in panels)
                p.Root.SetActive(active);
            if (active)
                nextRefresh = 0;
        }

        void Update()
        {
            if (!initialized)
                return;
            SetVisible(app != null && !app.IsOverlayOpen && app.View != null && app.View.Cockpit);
            if (!visible || Time.unscaledTime < nextRefresh)
                return;
            nextRefresh = Time.unscaledTime + Interval;
            var game = app != null ? app.CurrentGame : null;
            // Station.Profile clones once per tick, not five times per panel.
            JObject profile = game?.Station.Profile;
            if (catalog == null)
                catalog = StationUI.Catalog;
            var state = game?.Predictor.State;
            var f = new CockpitFlightSample();
            if (game != null && game.Playing && state != null)
            {
                f.Playing = true;
                f.Hub = state.Hub;
                f.Speed = state.Velocity.Length;
                f.Throttle = state.Throttle;
                f.Altitude = state.Position.Y;
                f.Energy = state.Energy;
                f.Cooldown = state.Cooldown;
                f.EngineOff = state.EngineOff;
                f.GearDown = state.GearDown;
                f.ServerDocked = game.Docked;
                if (game.Ships.TryGetValue(game.You, out RemoteShip ship))
                {
                    // 's' ship rows supply live HP/SH; 'cg'/'add' supply authoritative maxima.
                    // A negative HP sentinel means no current sample yet. A received zero
                    // is authoritative (and does not decide alive/dead, which has its own flag).
                    if (ship.Hp >= 0)
                    {
                        if (ship.HpMax > 0)
                        {
                            f.HullCurrent = game.Hp;
                            f.HullMaximum = ship.HpMax;
                        }
                        if (ship.ShieldMax > 0)
                        {
                            f.ShieldCurrent = game.Shield;
                            f.ShieldMaximum = ship.ShieldMax;
                        }
                    }
                }
            }
            var readouts = CockpitReadoutModel.Build(profile, f, catalog);
            bool contrast = (bool?)profile?["set"]?["cockpitContrast"] != false;
            for (int i = 0; i < panels.Length; i++)
            {
                Panel p = panels[i];
                if (p.Contrast != contrast)
                {
                    // Browser's user contrast toggle changes only the two glass gradient stops.
                    for (int stripe = 0; stripe < 16; stripe++)
                        p.OwnedMaterials[stripe].color = contrast
                            ? Tint(0x041016, .94f - .04f * stripe / 15f)
                            : Tint(0x05191f, .76f - .21f * stripe / 15f);
                    p.Contrast = contrast;
                }
                Paint(p, i, readouts, f, game);
            }
        }

        void OnDestroy()
        {
            foreach (var p in panels)
            {
                if (p == null)
                    continue;
                if (p.Camera != null)
                    p.Camera.targetTexture = null;
                if (p.Target != null)
                {
                    p.Target.Release();
                    OwnedUnityResources.Release(p.Target);
                }
                foreach (Material m in p.OwnedMaterials)
                    OwnedUnityResources.Release(m);
                if (p.Root != null)
                    OwnedUnityResources.Release(p.Root);
            }
            OwnedUnityResources.Release(quad);
            Screens = Array.Empty<Texture>();
            // Imported/builtin fonts and their materials belong to Resources, not this component.
        }
    }
}
