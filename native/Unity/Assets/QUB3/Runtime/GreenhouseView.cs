using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Vector3;

namespace Qub3.UnityClient
{
    // Presentation only. Local +Z is the inbound flight direction (wire +Z, Unity -Z),
    // local +X is the pilot's right. SectorGateVisual owns both traversable rings.
    public sealed class GreenhouseView : IDisposable
    {
        static readonly Color Hull = OriginalArt.ColorOf("#214256"), Deep = OriginalArt.ColorOf("#102437"),
            Pearl = OriginalArt.ColorOf("#b6d3cd"), Brass = OriginalArt.ColorOf("#cf8951"),
            Mint = OriginalArt.ColorOf("#7fffc3"), Sun = OriginalArt.ColorOf("#ffd477"),
            Fern = OriginalArt.ColorOf("#2ab678"), Lime = OriginalArt.ColorOf("#9fe557"),
            Glass = new Color(.27f, .88f, .9f, .12f);
        public Transform Root { get; }
        Material glass;
        Batch body, lamps, panes;
        JObject lastState;
        GameObject exitSignRoot;

        public GreenhouseView(Transform parent)
        {
            Root = new GameObject("Greenhouse").transform;
            Root.SetParent(parent, false);
            Root.localRotation = Quaternion.Euler(0, 180, 0);
        }

        public void MoveExterior(World world)
        {
            Root.localPosition = WorldView.Position(world.GardenGatePosition);
            Root.localRotation = Quaternion.Euler(0, 180 - (float)(world.GardenGateYaw * Mathf.Rad2Deg), 0);
        }

        public static V3? Gate(JArray gates, string to)
        {
            if (gates != null)
                foreach (var gate in gates)
                    if ((string)gate["to"] == to) return FlightState.Vector(gate["p"]);
            return null;
        }

        void Begin()
        {
            glass = new Material(Shader.Find("Sprites/Default")) { name = "Conservatory glass" };
            body = new Batch(Root, "Framework and beds", OriginalArt.Lit);
            lamps = new Batch(Root, "Wayfinding and grow lights", OriginalArt.Glow);
            panes = new Batch(Root, "Glazing", glass);
        }

        void Finish()
        {
            body.Apply(); lamps.Apply(); panes.Apply();
            body = lamps = panes = null; // WorldView releases all captured meshes with its root.
        }

        public void Dispose()
        {
            ClearExitGate();
            OwnedUnityResources.Release(glass);
        }

        // The Hub exit marker follows the authoritative gate position. Static greenhouse
        // geometry can be prepared before a world snapshot, then this small marker is attached.
        public void SetExitGate(JArray gates)
        {
            ClearExitGate();
            if (!(Gate(gates, "hub") is V3 exit)) return;
            exitSignRoot = new GameObject("Greenhouse Hub exit marker");
            exitSignRoot.transform.SetParent(Root, false);
            var sign = Quaternion.Inverse(Root.localRotation) * WorldView.Position(exit) + up * 58;
            var backing = new Batch(exitSignRoot.transform, "Exit marker backing", OriginalArt.Lit);
            var label = new Batch(exitSignRoot.transform, "Exit marker label", OriginalArt.Glow);
            backing.Box(sign, P(58, 17, 6), Deep);
            label.Sign("HUB", sign + forward * 4, 1.8f, Mint, true);
            backing.Apply();
            label.Apply();
        }

        public void ClearLiveState()
        {
            ClearExitGate();
            lastState = null;
            if (body != null && lamps != null) UpdateBeds(null);
        }

        void ClearExitGate()
        {
            if (!exitSignRoot) return;
            exitSignRoot.SetActive(false);
            foreach (var owner in exitSignRoot.GetComponentsInChildren<OwnedUnityResources>(true))
                owner.ReleaseMeshes();
            OwnedUnityResources.Release(exitSignRoot);
            exitSignRoot = null;
        }

        static Vector3 P(float x, float y, float z) => new Vector3(x, y, z);
        static Vector3 Radial(float turns) => P(Mathf.Cos(turns * 2 * Mathf.PI), 0, Mathf.Sin(turns * 2 * Mathf.PI));

        // Repeated glazed bays with a clerestory and copper ridge. No end walls across the air lane.
        void Vault(Vector3 basePoint, float width, float wall, float rise, float depth, int bays)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * width;
                var profile = new[] { P(x, 0, 0), P(x, wall, 0), P(x * .67f, wall + rise * .72f, 0), P(0, wall + rise, 0) };
                for (int k = 0; k < profile.Length - 1; k++)
                {
                    var a = basePoint + profile[k];
                    var b = basePoint + profile[k + 1];
                    var span = forward * depth;
                    panes.Quad(a, b, b + span, a + span, Glass);
                    if (k != 2 || side == 1) body.Beam(b, b + span, k == 2 ? 4 : 2, k == 2 ? Brass : Pearl);
                    if (k == 1) lamps.Beam(b - up * 1.8f, b + span - up * 1.8f, 1, Sun);
                    for (int i = 0; i <= bays; i++)
                    {
                        var offset = span * i / bays;
                        body.Beam(a + offset, b + offset, i == 0 || i == bays ? 4 : 2, Pearl);
                    }
                }
            }
        }

        // A common silhouette on the Hub wings and the private gallery's perimeter planters.
        void Border(Vector3 soil, float height)
        {
            for (int i = 0; i < 9; i++)
            {
                var tip = soil + (Radial(.382f * i) * (.17f + i * .044f) + up * (1 - i * .072f)) * height;
                body.Leaf(soil, tip, height * .145f, i % 3 == 0 ? Lime : Fern);
                if (i % 3 == 1) lamps.Box(tip, one * (height * .084f), Sun);
            }
        }

        public void Exterior()
        {
            Begin();
            // A tall open nave between two stepped, planted glasshouses. Keep the 42 m
            // gate trigger, approach from the station and return spawn clear on both sides.
            body.Box(P(0, -62, 62), P(436, 20, 168), Hull);
            lamps.Box(P(0, -58, -23), P(424, 2, 2), Mint);
            Undercarriage();
            Vault(P(0, -52, 0), 72, 124, 66, 140, 4);
            body.Box(P(0, 69, -4), P(175, 30, 10), Deep);
            lamps.Sign("GREENHOUSE", P(0, 69, -10), 2.65f, Mint);
            body.Box(P(0, 69, 144), P(175, 30, 8), Deep);
            lamps.Sign("GREENHOUSE", P(0, 69, 149), 2.65f, Mint, true);
            for (int s = -1; s <= 1; s += 2)
            {
                var wing = P(s * 144, -52, -16);
                Vault(wing, 71, 82, 51, 156, 4);
                for (int i = 0; i < 2; i++)
                {
                    var foot = wing + forward * (156 * i);
                    var a = foot - right * 71;
                    var b = foot + right * 71;
                    panes.Quad(a, b, b + up * 82, a + up * 82, Glass);
                    panes.Quad(a + up * 82, b + up * 82, b + P(-23, 119, 0), a + P(23, 119, 0), Glass);
                    panes.Quad(a + P(23, 119, 0), b + P(-23, 119, 0), foot + up * 133, foot + up * 133, Glass);
                    for (int j = -1; j <= 1; j++)
                    {
                        var post = foot + right * (j * 47);
                        body.Beam(post, post + up * (133 - 14 * Math.Abs(j)), 2, Brass);
                    }
                }
                for (int i = 0; i < 9; i++)
                    Border(wing + P((i % 3 - 1) * 31, 0, 42 + 36 * (i / 3)), 51 + (i * 19 % 42));
                // Sprouting crest and approach chevrons.
                lamps.Leaf(P(0, 86, -3), P(s * 43, s == 1 ? 122 : 110, -3), 12, s == 1 ? Lime : Fern);
                for (int i = 0; i < 2; i++)
                {
                    var tip = P(s * (50 + i * 11), 0, -7);
                    lamps.Beam(tip, tip + P(s * 7, 10, 0), 3, Sun);
                    lamps.Beam(tip, tip + P(s * 7, -10, 0), 3, Sun);
                }
            }
            Finish();
        }

        // These plates and low thrusters keep the flight-deck lane open and
        // are attached to the exterior root so they follow the travel ring.
        void Undercarriage()
        {
            body.Drum(P(0, -94, 64), 110, 116, 8, Deep);
            body.Drum(P(0, -86, 64), 116, 103, 5, Hull);
            body.Drum(P(0, -81, 64), 103, 96, 2, Brass);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int end = 0; end < 2; end++)
                {
                    float x = side * 158;
                    float z = end == 0 ? 12 : 116;
                    body.Beam(P(x, -69, z), P(side * 104, -92, 64), 7, Pearl);
                    body.Drum(P(x, -106, z), 22, 17, 16, Hull);
                    body.Drum(P(x, -111, z), 17, 12, 5, Brass);
                    lamps.Drum(P(x, -113, z), 12, 8, 2, Mint);
                    lamps.Beam(P(x, -115, z), P(x, -128, z), 5, new Color(.3f, 1f, .8f, .75f));
                }
            }
            for (int ring = 0; ring < 2; ring++)
            {
                float radius = ring == 0 ? 120 : 82;
                float height = ring == 0 ? -101 : -111;
                for (int i = 0; i < 48; i++)
                {
                    var a = P(0, height, 64) + Radial(i / 48f) * radius;
                    var b = P(0, height, 64) + Radial((i + 1f) / 48f) * radius;
                    lamps.Beam(a, b, ring == 0 ? 1.8f : 1.3f, ring == 0 ? Mint : Sun);
                }
            }
        }

        public void Interior(JArray gates)
        {
            Begin();
            Vault(P(0, -28, -396), 128, 76, 64, 560, 10);
            // Lower the apron under the return gate so the whole opening stays visible.
            body.Box(P(0, -59, -355), P(262, 10, 90), Deep);
            body.Box(P(0, -34, -71), P(262, 12, 478), Hull);
            body.Box(P(0, 10, 156), P(252, 76, 6), Deep);
            for (int s = -1; s <= 1; s += 2)
            {
                body.Box(P(s * 110, -23, -116), P(33, 10, 558), Brass);
                lamps.Box(P(s * 93, -20, -116), P(1, 1, 550), Sun);
                for (int i = 0; i < 18; i++) Border(P(s * 110, -18, i * 30 - 370), 18 + i * 13 % 25);
                body.Box(P(s * 60, 16, -2), P(3, 80, 5), Pearl);
                lamps.Box(P(s * 60, 16, -5), P(1.5f, 72, 1), Mint);
                lamps.Beam(P(s * 25, -27, -280), P(s * 25, -27, -64), 1.5f, Mint);
                for (int i = 0; i < 8; i++)
                    lamps.Beam(P(s * 14, -27, i * 26 - 265), P(0, -27, i * 26 - 254), 2.2f, Sun);
            }
            body.Box(P(0, 53, -2), P(124, 14, 6), Deep);
            lamps.Sign("DOCK", P(0, 53, -5.5f), 1.5f, Sun);
            body.Drum(P(0, -28, 0), 65, 65, 5, Deep);
            for (int i = 0; i < 32; i++)
                lamps.Beam(down * 22 + Radial(i / 32f) * 64, down * 22 + Radial((i + .86f) / 32f) * 64, 1.6f, Mint);
            // Four sealed, backlit cylinders on one raised bench. The console fits below
            // the planting line, leaving all four bowls visible even from the cockpit.
            body.Box(P(0, -10.5f, 122), P(174, 35, 38), Hull);
            lamps.Box(P(0, 5, 102), P(170, 1, 1), Sun);
            for (int i = 0; i < 4; i++) Pod(Bed(i));
            body.Box(P(0, -12, 76), P(12, 32, 6), Pearl);
            body.Box(P(0, 1, 74), P(22, 10, 5), Deep);
            lamps.Sign("CONSOLE", P(0, 3, 71), .46f, Mint);
            body.Box(P(0, -4, 71), P(24, 1, 6), Brass);
            for (int i = 0; i < 12; i++) lamps.Box(P(i * 1.6f - 8.8f, -3.4f, 69), P(1.1f, .3f, 1), i % 3 == 0 ? Sun : Pearl);
            var light = new GameObject("Warm grow light").AddComponent<Light>();
            light.transform.SetParent(Root, false);
            light.transform.localPosition = P(0, 37, 83);
            light.type = LightType.Point;
            light.range = 110;
            light.color = new Color(1, .84f, .62f);
            light.intensity = 1.25f;
            light.shadows = LightShadows.None;
            Finish();
            SetExitGate(gates);
            body = new Batch(Root, "Live crops", OriginalArt.Lit);
            lamps = new Batch(Root, "Pod status and fruit", OriginalArt.Glow);
            UpdateBeds(null);
        }

        static Vector3 Bed(int index) => P(40 * index - 60, 13, 122);

        void Pod(Vector3 p)
        {
            body.Drum(p - up * 6, 18, 16, 5, Pearl);
            body.Drum(p - up, 16, 14, 1, Deep);
            panes.Drum(p, 15, 15, 30, Glass, false);
            body.Drum(p + up * 30, 16, 16, 3, Pearl);
            body.Drum(p + up * 33, 15, 11, 3, Brass);
            lamps.Drum(p + up * 29, 15.4f, 15.4f, 1, Sun);
            body.Box(p + P(0, 33, -14), P(32, 7, 5), Deep);
            for (int s = -1; s <= 1; s += 2)
            {
                body.Box(p + P(s * 15, 15, 0), P(1.6f, 32, 2), Hull);
                lamps.Box(p + P(s * 15, 15, -1.2f), P(.45f, 29, .4f), Mint);
                var glint = p + P(s * 10, 0, -11.2f);
                panes.Beam(glint + up * 6, glint + up * 26, .42f, new Color(.75f, 1, 1, .32f));
            }
        }

        public void Sync(JObject state)
        {
            // BioState is replaced on receipt. No per-frame parsing, timers or speculative ripeness.
            if (body == null || ReferenceEquals(state, lastState)) return;
            UpdateBeds(state);
            lastState = state;
        }

        static JObject Species(JArray species, string seed)
        {
            if (species != null)
                foreach (var entry in species)
                    if (entry is JObject def && (string)def["id"] == seed) return def;
            return null;
        }

        void UpdateBeds(JObject state)
        {
            var plots = state?["plots"] as JArray;
            var species = state?["species"] as JArray;
            for (int i = 0; i < 4; i++) // legacy claims are never additional physical pods
            {
                var p = Bed(i);
                var plot = plots != null && i < plots.Count ? plots[i] as JObject : null;
                string seed = (string)plot?["seedId"];
                string label = "EMPTY";
                Color status = new Color(.46f, .68f, .8f);
                if (!string.IsNullOrEmpty(seed) && (bool?)plot["empty"] != true)
                {
                    var def = Species(species, seed);
                    int form = Mathf.Clamp((int?)def?["form"] ?? 0, 0, 35);
                    if (!ColorUtility.TryParseHtmlString((string)def?["color"] ?? "", out Color tint)) tint = Lime;
                    bool ready = (bool?)plot["ready"] == true;
                    bool paused = !ready && (bool?)plot["paused"] == true;
                    float growth = ready ? 1 : Mathf.Clamp01((float?)plot["progress"] ?? 0);
                    if (ready)
                    {
                        label = string.IsNullOrEmpty((string)plot["pending"]) ? "READY" : "HOLD";
                        status = Sun;
                    }
                    else if (paused)
                    {
                        string needs = (string)plot["missing"] ?? "";
                        label = needs == "H2O" ? "H2O" : needs.Contains("H2O") ? "H2O+" : "FEED";
                        status = new Color(1, .36f, .15f);
                        tint = Color.Lerp(tint, Brass, .42f);
                    }
                    else { label = "GROW"; status = Mint; }
                    Plant(p, form, tint, growth, ready);
                    if (growth > 0)
                        lamps.Box(p + P(14 * (growth - 1), 30.25f, -16.6f), P(28 * growth, .5f, .3f), status);
                }
                lamps.Sign((i + 1) + " " + label, p + P(0, 33.4f, -16.7f), .66f, status);
                lamps.Drum(p - up * 2, 16.7f, 16.5f, 1, status);
                lamps.Box(P(i * 4.8f - 7.2f, -1, 71), P(3.8f, 1.7f, .6f), status);
            }
            body.Apply(); lamps.Apply();
        }

        // The catalog's six consecutive blocks of six forms. All geometry is relative
        // to the soil; even a newly planted specimen retains its species silhouette.
        void Plant(Vector3 soil, int form, Color tint, float growth, bool ready)
        {
            int v = form % 6;
            float scale = .23f + .77f * Mathf.Sqrt(growth);
            Color stalk = Color.Lerp(Fern, tint, .33f);
            Color highlight = Color.Lerp(tint, Color.white, .36f);
            void Stem(Vector3 a, Vector3 b, float width) => body.Beam(soil + a * scale, soil + b * scale, scale * width, stalk);
            void Leaf(Vector3 a, Vector3 b, float width, Color color) => body.Leaf(soil + a * scale, soil + b * scale, scale * width, color);
            void Bud(Vector3 tip)
            {
                Leaf(tip - up * 1.5f, tip + up * 1.5f, 1.45f, highlight);
                if (ready) lamps.Box(soil + tip, one * 2.1f, Sun);
            }

            switch (form / 6)
            {
                case 0: // Fluted reed, paired spires, through to a whole crown of columns.
                    for (int i = 0; i <= v; i++)
                    {
                        var d = Radial((float)i / (v + 1));
                        var root = i == 0 ? zero : d * 4;
                        var tip = i == 0 ? up * 24 : d * 7 + up * (11 + (i * 7 + v) % 11);
                        Stem(root, tip, 2.8f - v * .22f);
                        for (int j = 0; j < 6; j++)
                        {
                            var node = Lerp(root, tip, .14f + j * .14f);
                            Leaf(node, node + Radial(j * (.5f - v * .034f)) * (6 - v * .4f) + up * 4, 1.6f, j % 2 == 0 ? tint : highlight);
                        }
                        Bud(tip);
                    }
                    break;
                case 1: // Climbing spirals: vary the turns, handedness and number of intertwined runners.
                    for (int i = 0; i <= v / 2; i++)
                    {
                        var node = zero;
                        for (int j = 1; j <= 16; j++)
                        {
                            var d = Radial(i / (1f + v / 2) + j * (v % 2 == 0 ? .06f : -.1f));
                            var tip = d * (3 + v * .7f) + up * (1.5f * j);
                            Stem(node, tip, 1.1f);
                            if (j % 2 == 0) Leaf(tip, tip + d * 5 + up * 2, 1.65f, tint);
                            if (j % 5 == 0) Bud(tip);
                            node = tip;
                        }
                    }
                    break;
                case 2: // Concentric whorls, from a low succulent to a tall starburst.
                    for (int tier = 0; tier < 3; tier++)
                    for (int i = 0; i < v + 4; i++)
                    {
                        var d = Radial((i + tier * .5f) / (v + 4));
                        var tip = d * (12 - tier * 3) + up * (4 + tier * 4 + v * 1.6f);
                        Leaf(zero, tip, 3.4f - .27f * v, tier == 0 ? stalk : tier == 1 ? tint : highlight);
                        if (tier == 2) Bud(tip);
                    }
                    break;
                case 3: // Forked fruit trees with staggered boughs and faceted canopies.
                    Stem(zero, up * 21, 2.4f);
                    for (int i = 0; i < 3 + v; i++)
                    {
                        var d = Radial(i * .382f);
                        var fork = up * (5 + 11f * i / (v + 2));
                        var tip = fork + d * (8 - i * .58f) + up * (v % 2 == 0 ? 4 : 6);
                        Stem(fork, tip, 1.4f);
                        Leaf(tip - up * 2, tip + up * 4, 4.1f - v * .24f, i % 2 == 0 ? tint : highlight);
                        Bud(tip - up * 2);
                    }
                    Leaf(up * 17, up * 26, 4, tint);
                    break;
                case 4: // A planar fan of scalloped blades, increasingly fine and steep.
                    for (int i = -v - 2; i <= v + 2; i++)
                    {
                        float t = (float)i / (v + 2);
                        var tip = P(12 * t, 24 - t * t * (16 - 2 * v), i % 2 == 0 ? 2 : -2);
                        Leaf(zero, tip, 2.7f - .25f * v, i % 2 == 0 ? tint : highlight);
                        Bud(tip);
                    }
                    break;
                case 5: // Bell, shelf and umbrella caps with satellite fruiting bodies.
                    for (int i = 0; i <= v; i++)
                    {
                        var foot = i == 0 ? zero : Radial((i - 1f) / v) * 8;
                        var tip = foot + up * (i == 0 ? 18 : 5 + i * 1.3f);
                        float radius = (i == 0 ? 9 : 4) * scale;
                        Stem(foot, tip, i == 0 ? 3 : 1.5f);
                        body.Drum(soil + tip * scale, radius, radius * (.16f + v * .12f), radius * .65f, tint);
                        lamps.Drum(soil + (tip - up * .35f) * scale, radius, radius, scale * .4f, ready ? Sun : highlight);
                        Bud(tip + up * (i == 0 ? 5.85f : 2.6f));
                    }
                    break;
            }
        }

        // Three static draws (lit, luminous, glass) plus two reusable crop draws. No
        // per-leaf GameObjects, cloned materials, colliders or frame-time mesh churn.
        sealed class Batch
        {
            readonly Mesh mesh;
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> indices = new List<int>();
            readonly List<Color32> colors = new List<Color32>();

            public Batch(Transform parent, string name, Material material)
            {
                var obj = new GameObject(name);
                obj.transform.SetParent(parent, false);
                mesh = new Mesh { name = name };
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                obj.AddComponent<OwnedUnityResources>().CaptureMeshes();
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            public void Apply()
            {
                mesh.Clear();
                if (vertices.Count > 0)
                {
                    mesh.SetVertices(vertices);
                    mesh.SetColors(colors);
                    mesh.SetTriangles(indices, 0);
                    mesh.RecalculateNormals();
                    vertices.Clear(); colors.Clear(); indices.Clear();
                }
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
            {
                int n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                colors.Add(color); colors.Add(color); colors.Add(color);
                indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
                if (d == c) return; // triangle
                vertices.Add(d); colors.Add(color);
                indices.Add(n); indices.Add(n + 2); indices.Add(n + 3);
            }

            void Face(Vector3 p, Vector3 x, Vector3 y, Color color) =>
                Quad(p - x - y, p + x - y, p + x + y, p - x + y, color);

            void Block(Vector3 p, Vector3 x, Vector3 y, Vector3 z, Color color)
            {
                Face(p + x, y, z, color); Face(p - x, z, y, color);
                Face(p + y, z, x, color); Face(p - y, x, z, color);
                Face(p + z, x, y, color); Face(p - z, y, x, color);
            }

            public void Box(Vector3 p, Vector3 size, Color color) =>
                Block(p, right * (.5f * size.x), up * (.5f * size.y), forward * (.5f * size.z), color);

            public void Beam(Vector3 a, Vector3 b, float width, Color color)
            {
                var rotation = Quaternion.FromToRotation(up, b - a);
                Block((a + b) * .5f, rotation * right * (.5f * width), (b - a) * .5f, rotation * forward * (.5f * width), color);
            }

            public void Leaf(Vector3 a, Vector3 b, float width, Color color)
            {
                var axis = (b - a).normalized;
                var x = Cross(Mathf.Abs(axis.z) < .95f ? forward : up, axis).normalized * width;
                var y = Cross(axis, x) * .6f;
                var mid = Lerp(a, b, .55f);
                for (int i = 0; i < 4; i++)
                {
                    var edge = mid + y;
                    Quad(b, mid + x, edge, edge, color);
                    Quad(a, edge, mid + x, mid + x, color);
                    (x, y) = (y, -x);
                }
            }

            public void Drum(Vector3 p, float bottom, float top, float height, Color color, bool capped = true)
            {
                var crown = p + up * height;
                const int sides = 24;
                for (int i = 0; i < sides; i++)
                {
                    var u = Radial((float)i / sides);
                    var v = Radial((i + 1f) / sides);
                    var a = p + u * bottom;
                    var b = crown + u * top;
                    var c = crown + v * top;
                    var d = p + v * bottom;
                    Quad(a, b, c, d, color);
                    if (!capped) continue;
                    Quad(crown, c, b, b, color);
                    Quad(p, a, d, d, color);
                }
            }

            // Five-bit rows for depth-tested voxel lettering in the existing light batch.
            static readonly Dictionary<char, long> Glyphs = new Dictionary<char, long>
            {
                ['1'] = 0x040C040404040E, ['2'] = 0x0E11010204081F, ['3'] = 0x1E01010E01011E, ['4'] = 0x02060A121F0202,
                ['A'] = 0x0E11111F111111, ['B'] = 0x1E11111E11111E, ['C'] = 0x0F10101010100F, ['D'] = 0x1E11111111111E,
                ['E'] = 0x1F10101E10101F, ['F'] = 0x1F10101E101010, ['G'] = 0x0F10101711110F, ['H'] = 0x1111111F111111,
                ['I'] = 0x0E04040404040E, ['K'] = 0x11121418141211, ['L'] = 0x1010101010101F, ['M'] = 0x111B1515111111,
                ['N'] = 0x11191915131311, ['O'] = 0x0E11111111110E, ['P'] = 0x1E11111E101010, ['R'] = 0x1E11111E141211,
                ['S'] = 0x0F10100E01011E, ['T'] = 0x1F040404040404, ['U'] = 0x1111111111110E, ['W'] = 0x1111111515150A,
                ['Y'] = 0x11110A04040404, ['+'] = 0x0004041F040400,
            };

            public void Sign(string text, Vector3 p, float pixel, Color color, bool reverse = false)
            {
                var across = reverse ? left : right;
                for (int i = 0; i < text.Length; i++)
                {
                    if (!Glyphs.TryGetValue(text[i], out long glyph)) continue;
                    for (int row = 0; row < 7; row++)
                    for (int col = 0; col < 5; col++)
                    {
                        if ((glyph & (1L << (row * 8 + col))) == 0) continue;
                        var center = p + (across * (6 * i - 3 * text.Length + 5 - col) + up * (row - 3)) * pixel;
                        Face(center, up * (.5f * pixel), across * (.5f * pixel), color);
                    }
                }
            }
        }
    }
}
