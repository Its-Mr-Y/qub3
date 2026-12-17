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
        public const string ContrastKey = "qub3.native.visuals.cockpitContrast";
        // Browser me.set.cockpitContrast (default on). Local PlayerPrefs; native-only store.
        public static bool HighContrast
        {
            get => PlayerPrefs.GetInt(ContrastKey, 1) != 0;
            set { PlayerPrefs.SetInt(ContrastKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }
        public const int ScreenLayer = 29; // must be reserved from the flight camera (see README)
        const float Interval = .1f;
        const float ShadowOffset = 1f; // canvas px; live text shadow (see CreateLabel)
        static Color Cyan => NativeUiTheme.Secondary;
        static Color Pink => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Hex(0xff7ad1)
            : NativeUiTheme.AccentHover;
        static Color White => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Hex(0xf6f0ff)
            : NativeUiTheme.InkBright;
        static Color Dim => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Hex(0xb7a2dc)
            : NativeUiTheme.InkDim;
        static Color Amber => NativeUiTheme.Gold;
        static Color TrackBg => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Tint(0xb87cff, .24f)
            : NativeUiTheme.CockpitTrack;
        static Color AbilityCardBg => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Tint(0x281048, .50f)
            : NativeUiTheme.WithAlpha(NativeUiTheme.SurfaceSelected, .50f);
        static Color AbilityCardBorder => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Tint(0xb87cff, .35f)
            : NativeUiTheme.WithAlpha(NativeUiTheme.BorderStrong, .45f);
        static Color AbilityTrackBg => NativeUiTheme.Preset == NativeUiThemePreset.Synthwave
            ? Tint(0xc98fff, .18f)
            : NativeUiTheme.CockpitTrack;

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
            public readonly List<Material> GlassStripes = new List<Material>(16);
            public readonly List<Material> GlassScanlines = new List<Material>();
            public readonly List<Material> GlassBrackets = new List<Material>(8);
            public Material GlassDivider;
            public TextMesh TitleLabel;
            public int Height,
                LabelIndex,
                ShapeIndex;
            public bool? Contrast;
            public int ThemeRevision = -1;
        }

        readonly Panel[] panels = new Panel[5];
        NativeApp app;
        Font font;
        bool visible,
            initialized,
            lastUltra;
        float nextRefresh;
        int lastThemeRevision = -1;
        Mesh quad;
        Shader flat;
        JObject catalog;

        static bool UltraResolutionActive() => Shader.GetGlobalFloat("_Qub3UltraFx") > 0.75f;

        static void TargetDimensions(int index, bool ultra, out int rtWidth, out int rtHeight)
        {
            if (ultra)
            {
                rtWidth = Width * 2;
                rtHeight = ScreenHeights[index] * 2;
            }
            else
            {
                rtWidth = 1152;
                rtHeight = index == 2 ? 718 : 526;
            }
        }

        static RenderTexture CreateScreenTarget(int index, bool ultra)
        {
            TargetDimensions(index, ultra, out int rtWidth, out int rtHeight);
            var target = new RenderTexture(
                rtWidth,
                rtHeight,
                0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear
            )
            {
                name = "QUB3 instrument " + ScreenIds[index],
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = true,
                autoGenerateMips = true,
            };
            target.Create();
            return target;
        }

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
            lastUltra = UltraResolutionActive();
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
                p.Camera.nearClipPlane = .1f;
                p.Camera.farClipPlane = 20;
                p.Camera.clearFlags = CameraClearFlags.SolidColor;
                p.Camera.backgroundColor = Color.clear;
                p.Camera.cullingMask = 1 << ScreenLayer;
                p.Camera.allowHDR = false;
                p.Camera.allowMSAA = false;
                p.Camera.enabled = false;
                p.Target = CreateScreenTarget(i, lastUltra);
                p.Camera.targetTexture = p.Target;
                p.Camera.aspect = (float)Width / height;
                Screens[i] = p.Target;
                BuildGlass(p, i);
                p.Root.SetActive(false);
            }
            initialized = true;
        }

        void BuildGlass(Panel p, int index)
        {
            // Contiguous opaque-backed bands (>= 0.92 alpha) prevent bright exterior stars/bloom bleed.
            for (int i = 0; i < 16; i++)
            {
                float y0 = (p.Height * i) / 16f;
                float y1 = (p.Height * (i + 1)) / 16f;
                p.GlassStripes.Add(StaticRect(
                    p,
                    0,
                    y0,
                    Width,
                    y1 - y0,
                    Color.clear
                ));
            }
            for (int y = 8; y < p.Height; y += 12)
                p.GlassScanlines.Add(StaticRect(p, 0, y, Width, 1, Color.clear));
            for (int sx = 0; sx < 2; sx++)
            for (int sy = 0; sy < 2; sy++)
            {
                float x = sx == 0 ? 2 : Width - 2,
                    y = sy == 0 ? 2 : p.Height - 2;
                p.GlassBrackets.Add(StaticRect(p, sx == 0 ? x : x - 44, y - 1.5f, 44, 3, Color.clear));
                p.GlassBrackets.Add(StaticRect(p, x - 1.5f, sy == 0 ? y : y - 27, 3, 27, Color.clear));
            }
            p.GlassDivider = StaticRect(p, 32, 62, Width - 64, 1, Color.clear);
            p.TitleLabel = StaticText(p, Titles[index], 32, 44, 26, Pink);
            ApplyGlassTheme(p, HighContrast, NativeUiTheme.Revision);
        }

        void ApplyGlassTheme(Panel p, bool contrast, int themeRevision)
        {
            bool synthwave = NativeUiTheme.Preset == NativeUiThemePreset.Synthwave;
            Color hiCol = synthwave ? Hex(0x0b0518) : NativeUiTheme.CockpitScreenBgHighContrast;
            Color loCol = synthwave ? Hex(0x130828) : NativeUiTheme.CockpitScreenBg;
            Color baseCol = contrast ? hiCol : loCol;
            if (p.Camera != null)
                p.Camera.backgroundColor = new Color(baseCol.r * .92f, baseCol.g * .92f, baseCol.b * .92f, .92f);
            for (int stripe = 0; stripe < p.GlassStripes.Count; stripe++)
            {
                Color c = baseCol;
                c.a = contrast ? .97f - .03f * stripe / 15f : .94f - .02f * stripe / 15f;
                p.GlassStripes[stripe].color = c;
            }
            Color scan = NativeUiTheme.WithAlpha(NativeUiTheme.Accent, .12f);
            for (int i = 0; i < p.GlassScanlines.Count; i++)
                p.GlassScanlines[i].color = scan;
            Color bracket = synthwave
                ? Tint(0xff5ec4, .88f)
                : NativeUiTheme.WithAlpha(NativeUiTheme.AccentHover, .88f);
            for (int i = 0; i < p.GlassBrackets.Count; i++)
                p.GlassBrackets[i].color = bracket;
            if (p.GlassDivider != null)
                p.GlassDivider.color = NativeUiTheme.WithAlpha(NativeUiTheme.AccentSoft, .30f);
            if (p.TitleLabel != null)
                p.TitleLabel.color = Pink;
            p.Contrast = contrast;
            p.ThemeRevision = themeRevision;
        }

        Material StaticRect(Panel p, float x, float y, float w, float h, Color color)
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
            return material;
        }

        TextMesh StaticText(Panel p, string value, float x, float y, float size, Color color)
        {
            var label = CreateLabel(p);
            PutLabel(p, label, value, x, y, size, color);
            return label;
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
            // Live text() draws rgba(0,0,0,.9) shadowBlur 2. Approximated by a black copy
            // 1 canvas px down-right, behind the label (child of the pooled label, so it
            // is pooled, shown/hidden and re-texted together with it).
            var shadowObj = new GameObject("readout shadow");
            shadowObj.layer = ScreenLayer;
            shadowObj.transform.SetParent(obj.transform, false);
            shadowObj.transform.localPosition = new Vector3(ShadowOffset, -ShadowOffset, .5f);
            var shadow = shadowObj.AddComponent<TextMesh>();
            shadow.fontSize = 100;
            shadow.characterSize = 1;
            shadow.anchor = TextAnchor.LowerLeft;
            shadow.alignment = TextAlignment.Left;
            shadow.richText = false;
            shadow.color = new Color(0, 0, 0, .9f);
            var shadowRenderer = shadowObj.GetComponent<MeshRenderer>();
            shadowRenderer.sharedMaterial = font.material;
            shadowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            shadowRenderer.receiveShadows = false;
            shadowRenderer.sortingOrder = 499;
            return mesh;
        }

        void PutLabel(
            Panel p,
            TextMesh label,
            string value,
            float x,
            float y,
            float size,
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
            // Shadow child (created in CreateLabel) mirrors the label's font, size and text.
            var shadow = label.transform.GetChild(0).GetComponent<TextMesh>();
            shadow.characterSize = label.characterSize;
            if (shadow.font != face)
            {
                shadow.font = face;
                shadow.GetComponent<MeshRenderer>().sharedMaterial = face.material;
            }
            shadow.text = display;
        }

        void Text(Panel p, string value, float x, float y, float size, Color color)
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
            Rect(p, 32, y + 15, Width - 64, 9, TrackBg);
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
                // _cockpit.js nav: dock guidance, else the Haven route, else up to three gates.
                if (r.NavDockLine != null)
                {
                    Text(p, r.NavDockLine, 32, 211, 30, Cyan);
                    Wrap(p, r.NavHint, 254, 27, White, 2);
                }
                else if (r.NavRouteActive)
                {
                    Text(p, r.NavRouteLine, 32, 211, 30, Cyan);
                    Wrap(p, r.NavHint, 254, 29, White, 2);
                }
                else
                    for (int g = 0; g < r.GateLines.Length; g++)
                        Text(p, r.GateLines[g], 32, 211 + 37 * g, 30, r.GateAmber[g] ? Amber : Cyan);
                Text(p, r.LinkLine, 32, h - 24, 25, Dim);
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
                Text(p, r.EngineLabel, 32, 398, 28, f.EngineOff ? Amber : Cyan);
                Text(p, r.GearLabel, Width - 310, 398, 28, f.GearDown ? Amber : Dim);
                Wrap(p, r.FlightBottom, h - 44, 23, Dim, 2);
            }
            else if (id == 3)
            {
                Text(p, r.Hold, 32, 135, 62, White);
                Text(p, "HOLD", Width - 188, 135, 30, Dim);
                float y = 182;
                bool goal = !string.IsNullOrEmpty(r.OrderGoal);
                if (goal)
                    y = Wrap(p, r.OrderGoal, y, 30, Amber, 1) + 3;
                for (int i = 0; i < Math.Min(goal ? 1 : 2, r.Cargo.Length); i++)
                    y = Wrap(p, r.Cargo[i], y, 30, Cyan, 1) + 3;
                if (r.Cargo.Length == 0)
                    Text(p, r.CargoSummary, 32, y, 30, Dim);
                if (r.FishLine != null)
                {
                    Text(p, r.FishLine, 32, h - 92, 30, Amber);
                    Text(p, r.FishDetail, 32, h - 53, 26, Cyan);
                }
                else
                    Wrap(p, r.WeaponsLine ?? r.WeaponSummary, h - 85, 29, White, 2);
                Text(p, r.ToolsFooter, 32, h - 22, 25, Dim);
            }
            else
            {
                // _cockpit.js abilities: exactly three 74px rows at 78+82*i.
                // The key text, name, status and recovered (NOT remaining) bar are
                // read-only projections of accepted SkillPresentation timers.
                for (int i = 0; i < 3; i++)
                {
                    int y = 78 + i * 82;
                    Rect(p, 24, y, Width - 48, 74, AbilityCardBg);
                    // Live strokeRect runs at lineWidth 3 (left from the corner brackets), centred on the card edge.
                    Rect(p, 22.5f, y - 1.5f, Width - 45, 3, AbilityCardBorder);
                    Rect(p, 22.5f, y + 72.5f, Width - 45, 3, AbilityCardBorder);
                    Rect(p, 22.5f, y + 1.5f, 3, 71, AbilityCardBorder);
                    Rect(p, Width - 25.5f, y + 1.5f, 3, 71, AbilityCardBorder);
                    SkillPresentation.Card card =
                        game != null && f.Playing ? game.Skills.Get(i) : null;
                    bool enabled = game != null && game.SkillRequestsSupported;
                    string key = r.AbilityKeys[i];
                    string state = card?.State ?? "UNKNOWN";
                    // Browser colors: READY cyan, ACTIVE white, COOLDOWN amber.
                    // Unknown and destroyed are native-only, and must never appear ready.
                    Color color =
                        state == "READY" ? Cyan
                        : state == "ACTIVE" ? White
                        : Amber;
                    // Live: min(40, 100 / measureText * 40), unrounded.
                    Text(
                        p,
                        key,
                        44,
                        y + 43,
                        Mathf.Min(40f, 4000f / Mathf.Max(1f, Measure(key, 40))),
                        color
                    );
                    Text(p, card?.Skill.Name ?? "UNKNOWN", 150, y + 29, 35, White);
                    string status =
                        card == null ? "UNKNOWN"
                        : card.Remaining > 0 ? card.Countdown + " · " + state
                        : state;
                    Text(p, enabled ? status : "READ ONLY · " + status, 150, y + 54, 24, color);
                    Rect(p, 44, y + 63, Width - 88, 5, AbilityTrackBg);
                    if (card?.Fill.HasValue == true)
                        Rect(p, 44, y + 63, (Width - 88) * (1f - (float)card.Fill.Value), 5, color);
                }
                // Panel is 351px tall; the third card ends at y=316, so the footer sits below it.
                Text(p, "KEYS / CONTROLLER BINDINGS", 32, h - 9, 22, Dim);
            }
            for (int i = p.LabelIndex; i < p.Labels.Count; i++)
                p.Labels[i].gameObject.SetActive(false);
            for (int i = p.ShapeIndex; i < p.Shapes.Count; i++)
                p.Shapes[i].SetActive(false);
            p.Camera.Render();
        }

        readonly FirstOutingRoute havenRoute = new FirstOutingRoute();

        // Live cockpitReadouts() inputs, all from state the client already holds.
        CockpitExtras BuildExtras(Game game, FlightState s, JObject profile, ref CockpitFlightSample f)
        {
            var x = new CockpitExtras
            {
                SectorId = game.Sector,
                GravityReadout = game.World.GravityEnabled ? HudReadout.GravityLabel(s) : null,
                CarrierApproach = HudReadout.CarrierApproachLabel(game.World, game.Sector, s.Position),
                PingMs = game.Session != null ? game.Session.PingMs : 0,
                KeyEngine = app.CockpitKey("engine"),
                KeyGear = app.CockpitKey("gear"),
                KeyMode = app.CockpitKey("mode"),
                KeyView = app.CockpitKey("pov"),
                KeyBrake = app.CockpitKey("brake"),
                AbilityKeys = new[]
                {
                    app.CockpitKey("flare"),
                    app.CockpitKey("repair"),
                    app.CockpitKey("skill"),
                },
                EngineOffAlive = game.LocalAlive && s.EngineOff && !s.Parked,
            };
            int tool = app.CockpitToolMode();
            x.ToolOn = tool != 0;
            x.Rig = tool == 2;
            x.Scoop = tool == 3;
            bool hub = game.Sector == "hub";
            if (hub && game.LocalAlive && !s.Parked && !game.Docked)
            {
                bool cargo = false;
                if (profile?["cargo"] is JObject held && catalog?["VAULT_KEYS"] is JArray keys)
                    foreach (JToken k in keys)
                        if (k.Type == JTokenType.String && held[(string)k] is JToken n
                            && (n.Type == JTokenType.Integer || n.Type == JTokenType.Float) && (double)n > 0)
                        {
                            cargo = true;
                            break;
                        }
                var p = s.Position;
                var v = s.Velocity;
                x.Dock = CockpitDockGuidance.Compute(p.X, p.Y, p.Z, v.X, v.Y, v.Z,
                    s.Rotation.X, s.Rotation.Z, s.GearDown, s.EngineOff, s.Parked, cargo, s.GearDown,
                    x.KeyGear, x.KeyBrake);
            }
            var world = game.World;
            if (world != null && world.Ready && world.Gates != null)
            {
                var to = new List<string>(3);
                var dist = new List<double>(3);
                foreach (JToken token in world.Gates)
                {
                    if (!(token is JObject g) || g["to"]?.Type != JTokenType.String
                        || !(g["p"] is JArray a) || a.Count != 3)
                        continue;
                    var at = world.GatePosition((string)g["to"], new V3((double)a[0], (double)a[1], (double)a[2]));
                    // The Hub has more gates than the panel's three lines. Show the
                    // nearest three so the test gate can move into view on approach.
                    double distance = (at - s.Position).Length;
                    int index = 0;
                    while (index < dist.Count && dist[index] <= distance) index++;
                    if (index >= 3) continue;
                    if (dist.Count == 3) { dist.RemoveAt(2); to.RemoveAt(2); }
                    to.Insert(index, (string)g["to"]);
                    dist.Insert(index, distance);
                }
                x.GateTo = to.ToArray();
                x.GateDistance = dist.ToArray();
            }
            var hint = havenRoute.Advance(world, game.Generation, game.MatchMid, game.WorldEpoch,
                game.Predictor.Spawn, game.Sector, game.LocalAlive, true,
                FirstOutingGuide.From(game.Station.GuideProfile, game.Sector)?.Destination, s.Position);
            if (hint != null)
            {
                x.RouteStep = hint.Step;
                x.RouteDistance = hint.Distance;
                x.RouteLabel = hint.Label;
            }
            game.Ships.TryGetValue(game.You, out RemoteShip ship);
            string first = WeaponReadout.CatalogName(ship?.Loadout, "wep", catalog, "WEAPONS", game.Station.Supported);
            string second = WeaponReadout.CatalogName(ship?.Loadout, "wep2", catalog, "WEAPONS", game.Station.Supported);
            x.Weapon = first == HudReadout.Unavailable ? null : first;
            x.Secondary = second == HudReadout.Unavailable ? null : second;
            var fish = game.Fishing?.Phase?.Snapshot;
            if (fish != null && fish.Phase != Qub3.Native.FishingPolicy.FishingPhase.Ended)
            {
                x.HasFish = true;
                x.FishPhase = fish.Phase.ToString();
                x.FishGas = fish.Gas;
                x.FishDrag = fish.Drag;
            }
            try
            {
                x.OrderGoal = app.Services != null ? app.Services.PinnedGoalText(game.Docked, profile) : "";
            }
            catch (Exception)
            {
                x.OrderGoal = ""; // catalog not loaded yet
            }
            f.ToolBinding = x.KeyMode;
            return x;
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

        void RebuildTargets(bool ultra)
        {
            lastUltra = ultra;
            for (int i = 0; i < panels.Length; i++)
            {
                Panel p = panels[i];
                if (p == null)
                    continue;
                RenderTexture old = p.Target;
                if (p.Camera != null)
                    p.Camera.targetTexture = null;
                p.Target = CreateScreenTarget(i, ultra);
                if (p.Camera != null)
                {
                    p.Camera.targetTexture = p.Target;
                    p.Camera.aspect = (float)Width / p.Height;
                }
                Screens[i] = p.Target;
                if (app != null && app.View != null)
                    app.View.BindCockpitScreen(ScreenIds[i], p.Target);
                if (old != null)
                {
                    old.Release();
                    OwnedUnityResources.Release(old);
                }
            }
            nextRefresh = 0;
        }

        void LateUpdate()
        {
            if (!initialized)
                return;
            SetVisible(app != null && !app.IsOverlayOpen && app.View != null && app.View.Cockpit);
            bool ultra = UltraResolutionActive();
            if (ultra != lastUltra)
                RebuildTargets(ultra);
            int themeRev = NativeUiTheme.Revision;
            if (lastThemeRevision != themeRev)
            {
                lastThemeRevision = themeRev;
                nextRefresh = 0;
            }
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
                f.Parked = state.Parked;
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
            if (game != null && game.Playing && state != null)
                f.Extras = BuildExtras(game, state, profile, ref f);
            var readouts = CockpitReadoutModel.Build(profile, f, catalog);
            bool contrast = HighContrast;
            for (int i = 0; i < panels.Length; i++)
            {
                Panel p = panels[i];
                if (p.Contrast != contrast || p.ThemeRevision != themeRev)
                    ApplyGlassTheme(p, contrast, themeRev);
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
