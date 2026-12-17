using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // One rig on each ordinary hull clone. Faces +Z; the creator uses exactly the
    // same model (including the controls), without a hull or a different LOD.
    [ExecuteAlways] // The same mesh leases cover edit-mode preview renders.
    public sealed class PilotArt : MonoBehaviour
    {
        static readonly string[] Species = { "Human", "Alien", "Robot" };
        static readonly string[,] Faces = {
            { "Bright", "Wink", "Specs" },
            { "Orbit", "Third eye", "Starry" },
            { "Pixel grin", "Cyclops", "Hearts" }
        };
        static readonly string[,] Features = {
            { "Side sweep", "Twin buns", "Frost hawk" },
            { "Feelers", "Coral", "Sail" },
            { "Aerial", "Cat ears", "Turbines" }
        };
        static readonly (string label, int rgb)[,] Swatches = {
            { ("Honey", 0xeaa16e), ("Umber", 0x743e34), ("Copper", 0xb86842),
              ("Almond", 0xd38859), ("Peach", 0xffc59d), ("Rose", 0xffd6c7) },
            { ("Mint", 0x50e3b0), ("Lilac", 0xc994ff), ("Lagoon", 0x49c9ff),
              ("Papaya", 0xff9371), ("Sprout", 0xb3ec61), ("Orchid", 0xfa83c5) },
            { ("Pearl", 0xdeeaf7), ("Brass", 0xe29c43), ("Alloy", 0x81a1c2),
              ("Cerise", 0xe35c75), ("Oxide", 0x49bfbe), ("Iris", 0x977dd8) },
            { ("Graphite", 0x34415a), ("Merlot", 0x9e284b), ("Cobalt", 0x305cd1),
              ("Juniper", 0x0d776b), ("Violet", 0x783eb4), ("Ember", 0xb83d20) },
            { ("Ice", 0x98ecff), ("Lime", 0xbbff69), ("Candy", 0xffabd7),
              ("Solar", 0xffcd46), ("Ivory", 0xfff3de), ("Aqua", 0x47ffcf) }
        };

        static int Row(int slot, int species) => slot == 3 ? Mathf.Clamp(species, 0, 2) : slot - 1;

        public static string Label(int slot, int index, int species)
        {
            species = Mathf.Clamp(species, 0, 2);
            index = Mathf.Clamp(index, 0, slot < 3 ? 2 : 5);
            switch (slot)
            {
                case 0: return Species[index];
                case 1: return Faces[species, index];
                case 2: return Features[species, index];
                case 3: case 4: case 5: return Swatches[Row(slot, species), index].label;
                default: return "";
            }
        }

        static Color Rgb(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        public static Color ColorFor(int slot, int index, int species) =>
            slot >= 3 && slot <= 5 ? Rgb(Swatches[Row(slot, species), Mathf.Clamp(index, 0, 5)].rgb) : Color.white;

        // Unity remaps these references onto the clone. No actor lookup or
        // renderer replacement on appearance changes (preserves layers/shadow mode).
        [SerializeField] MeshFilter body, controls, head, lights;
        string requested;
        Parts owned;
        float lastPitch, lastRoll;
        static readonly Vector3 HeadPivot = new Vector3(0, 2, -2);
        static readonly Vector3 YokePivot = new Vector3(0, -7, 1);
        const float Unit = 1f / 32f;

        public static GameObject Build(Transform parent, string look)
        {
            var root = new GameObject("Seated pilot");
            try
            {
                Install(root, root.transform);
                Apply(root, look);
                root.transform.SetParent(parent, false);
                return root;
            }
            catch { OwnedUnityResources.Release(root); throw; }
        }

        internal static void Install(GameObject model, Transform mount)
        {
            var rig = model.AddComponent<PilotArt>();
            rig.body = Filter(mount, "Seat pilot", Vector3.zero, OriginalArt.Lit);
            rig.controls = Filter(mount, "Yoke pilot", YokePivot, OriginalArt.Lit);
            rig.head = Filter(mount, "Head pilot", HeadPivot, OriginalArt.Lit);
            rig.lights = Filter(rig.head.transform, "Eyes pilot", Vector3.zero, OriginalArt.Glow);
            rig.Bind(Defaults);
        }

        static MeshFilter Filter(Transform parent, string name, Vector3 pivot, Material material)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = pivot * Unit;
            var filter = part.AddComponent<MeshFilter>();
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            return filter;
        }

        public static void Apply(GameObject shipModel, string look)
        {
            if (!shipModel || !shipModel.TryGetComponent<PilotArt>(out var rig)) return;
            if (!PilotStyle.Valid(look)) look = PilotStyle.DefaultLook;
            if (look == rig.requested) return;
            rig.requested = look;
            // Newly remeshed under a hidden actor? Don't lease native meshes
            // until first activation (Unity can omit OnDestroy otherwise).
            if (shipModel.activeInHierarchy) rig.Refresh();
        }

        public static void Pose(GameObject shipModel, float pitch, float roll)
        {
            if (!shipModel || !shipModel.TryGetComponent<PilotArt>(out var rig)) return;
            pitch = float.IsFinite(pitch) ? Mathf.Clamp(pitch, -1f, 1f) : 0f;
            roll = float.IsFinite(roll) ? Mathf.Clamp(roll, -1f, 1f) : 0f;
            if (rig.lastPitch == pitch && rig.lastRoll == roll) return;
            rig.lastPitch = pitch;
            rig.lastRoll = roll;
            rig.head.transform.localRotation = Quaternion.Euler(4f * pitch, 0, 5f * roll);
            // Forearms, fingers AND the yoke are one rigid part, pivoting at the elbows.
            rig.controls.transform.localRotation = Quaternion.Euler(6f * pitch, 0, 7f * roll);
        }

        // The one default set lives with OriginalArt.Templates. Non-default
        // styles are shared only between live users, never keyed into Templates.
        static Parts defaults;
        static Parts Defaults => defaults != null && defaults.Body ? defaults : (defaults = new Parts(PilotStyle.DefaultLook));
        static readonly Dictionary<string, Parts> Live = new Dictionary<string, Parts>();

        void Bind(Parts parts)
        {
            body.sharedMesh = parts.Body;
            controls.sharedMesh = parts.Controls;
            head.sharedMesh = parts.Head;
            lights.sharedMesh = parts.Lights;
        }

        void Refresh()
        {
            if (string.IsNullOrEmpty(requested) || (owned?.Look ?? PilotStyle.DefaultLook) == requested) return;
            Parts next = null;
            if (requested != PilotStyle.DefaultLook)
            {
                if (!Live.TryGetValue(requested, out next)) Live.Add(requested, next = new Parts(requested));
                next.Users++;
            }
            Bind(next ?? Defaults);
            Release();
            owned = next;
        }

        void OnEnable() => Refresh();
        void OnDestroy() => Release();

        void Release()
        {
            if (owned != null && --owned.Users == 0)
            {
                Live.Remove(owned.Look);
                owned.Dispose();
            }
            owned = null;
        }

        sealed class Parts
        {
            public readonly string Look;
            public readonly Mesh Body, Controls, Head, Lights;
            public int Users;

            public Parts(string look)
            {
                Look = look;
                int species = look[0] - '0', face = look[1] - '0', feature = look[2] - '0';
                Color tone = ColorFor(3, look[3] - '0', species);
                Color suit = ColorFor(4, look[4] - '0', species);
                Color trim = ColorFor(5, look[5] - '0', species);
                var b = new Blocks();
                var glow = new Blocks();
                try
                {
                    Suit(b, species, suit, trim, tone);
                    Body = b.Finish("Pilot seat and suit", Vector3.zero);
                    Yoke(b, species, suit, trim);
                    Controls = b.Finish("Pilot arms and yoke", YokePivot);
                    switch (species)
                    {
                        case 0: Human(b, glow, face, feature, tone, suit, trim); break;
                        case 1: Alien(b, glow, face, feature, tone, suit, trim); break;
                        case 2: Robot(b, glow, face, feature, tone, suit, trim); break;
                    }
                    Head = b.Finish("Pilot head", HeadPivot);
                    Lights = glow.Finish("Pilot eye lights", HeadPivot);
                }
                catch { Dispose(); throw; }
            }

            public void Dispose()
            {
                OwnedUnityResources.Release(Body);
                OwnedUnityResources.Release(Controls);
                OwnedUnityResources.Release(Head);
                OwnedUnityResources.Release(Lights);
            }
        }

        // Flat, palette-coloured voxel runs. Emit one indexed quad per box side
        // rather than dozens of individual cells for every solid panel.
        sealed class Blocks
        {
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color32> colors = new List<Color32>();
            readonly List<int> triangles = new List<int>();

            public void Box(Color color, float x, float y, float z, float width, float height, float depth)
            {
                Vector3 center = new Vector3(x, y, z);
                Vector3 w = Vector3.right * (width * .5f), h = Vector3.up * (height * .5f), d = Vector3.forward * (depth * .5f);
                Quad(center + d, w, h, Vector3.forward, color);
                Quad(center - d, h, w, Vector3.back, color);
                Quad(center + w, h, d, Vector3.right, color);
                Quad(center - w, d, h, Vector3.left, color);
                Quad(center + h, d, w, Vector3.up, color);
                Quad(center - h, w, d, Vector3.down, color);
            }

            void Quad(Vector3 c, Vector3 a, Vector3 b, Vector3 normal, Color32 color)
            {
                int start = vertices.Count;
                vertices.Add(c - a - b); vertices.Add(c + a - b);
                vertices.Add(c + a + b); vertices.Add(c - a + b);
                for (int i = 0; i < 4; i++) { normals.Add(normal); colors.Add(color); }
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            public Mesh Finish(string name, Vector3 pivot)
            {
                for (int i = 0; i < vertices.Count; i++) vertices[i] = (vertices[i] - pivot) * Unit;
                var mesh = new Mesh { name = name };
                try
                {
                    mesh.SetVertices(vertices);
                    mesh.SetNormals(normals);
                    mesh.SetColors(colors);
                    mesh.SetTriangles(triangles, 0);
                }
                catch { OwnedUnityResources.Release(mesh); throw; }
                vertices.Clear(); normals.Clear(); colors.Clear(); triangles.Clear();
                return mesh;
            }
        }

        static readonly Color Ink = Rgb(0x101629), Rubber = Rgb(0x212d42), Steel = Rgb(0x627592);
        static readonly Color Ice = Rgb(0xcfeaff), Led = Rgb(0x65fff2), White = Rgb(0xfffbf1);
        static Color Shade(Color c) => Color.Lerp(c, Ink, .38f);
        static Color Light(Color c) => Color.Lerp(c, White, .32f);

        static void Suit(Blocks b, int species, Color suit, Color trim, Color tone)
        {
            // Bucket seat with padded wings. Keep it below and aft of the head
            // so even from behind the pilot reads against the hull.
            b.Box(Ink, 0, -13, -4, 17, 3, 15);
            b.Box(Rubber, 0, -7, -11, 16, 13, 3);
            b.Box(Steel, 0, -3, -12.5f, 11, 2, 1);
            b.Box(trim, 0, -3, -13, 6, 1, .7f);
            b.Box(Shade(suit), 0, -9, -3, 13, 6, 10);
            b.Box(suit, 0, -5, -3, 14, 7, 11);
            b.Box(Ink, 0, -1, -2, 12, 2, 8.5f);
            b.Box(trim, 0, -.7f, -2, 11, 1.2f, 10);
            b.Box(Rubber, 0, .3f, -2, 9, 2, 8);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(Rubber, s * 8, -8, -8, 2.5f, 11, 6);
                b.Box(suit, s * 8, -4, -3, 5, 4, 7);
                b.Box(trim, s * 8, -2.5f, -3, 5.5f, 1.5f, 7.5f);
                b.Box(Shade(suit), s * 4.8f, -12.5f, 3, 5, 3.5f, 9);
                b.Box(suit, s * 4.8f, -12.4f, 6, 5.2f, 4, 4);
                b.Box(Rubber, s * 4.8f, -14, 7, 5.5f, 4, 6);
                b.Box(Steel, s * 4.8f, -13.5f, 9.7f, 4.5f, 2, 1.5f);
                b.Box(trim, s * 4.8f, -11.3f, 8, 4, 1.2f, 1);
                if (species == 2)
                {
                    b.Box(tone, s * 4.7f, -4.5f, 2.6f, 3, 5, 1.5f);
                    b.Box(Shade(tone), s * 4.7f, -7.5f, 2.6f, 3, 1, 1);
                }
                else
                {
                    b.Box(Rubber, s * 4.8f, -5.5f, 2.7f, 2.5f, 7, 1.2f);
                    b.Box(trim, s * 4.8f, -4.5f, 3.3f, 1.5f, 4, 1);
                    b.Box(Ice, s * 4.8f, -6.6f, 3.5f, 2.3f, 1, 1);
                }
            }
            // Chest instrument, clear of the yoke crossbar.
            b.Box(Ink, 0, -4.6f, 2.9f, 5.5f, 3.8f, 1.4f);
            b.Box(trim, 0, -4.1f, 3.6f, 4, 1, .7f);
            b.Box(Led, 1.5f, -5.5f, 3.6f, 1, .7f, .7f);
            b.Box(Steel, -.7f, -5.5f, 3.6f, 2.5f, .7f, .7f);
        }

        static void Yoke(Blocks b, int species, Color suit, Color trim)
        {
            b.Box(Ink, 0, -10, 10, 2, 6, 3);
            b.Box(Steel, 0, -8.5f, 10.5f, 15, 2, 2);
            b.Box(Rubber, 0, -8, 11, 5, 3.5f, 3);
            b.Box(Led, 0, -7.5f, 12.5f, 3, .8f, .6f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(suit, s * 9, -6, -1, 4, 5, 6);
                b.Box(Shade(suit), s * 9, -6.4f, 3, 4.5f, 4, 5);
                b.Box(trim, s * 9, -6.1f, 5, 4.9f, 4, 2);
                b.Box(Rubber, s * 8.3f, -6.3f, 7.3f, 5, 4, 4);
                // Grip runs vertically through the palm. Stagger the knuckles
                // and hooked thumb around it, leaving the red hat switch exposed.
                b.Box(Ink, s * 7.5f, -6, 10.4f, 2.5f, 7.5f, 2.6f);
                b.Box(Rgb(0xff6757), s * 7.5f, -2.2f, 10.4f, 1.8f, .8f, 1.6f);
                b.Box(Rubber, s * 9.3f, -6, 10, 2.5f, 4, 4);
                b.Box(trim, s * 9.5f, -5.7f, 10.2f, 2.4f, 3, 4);
                b.Box(Rubber, s * 6.3f, -5.2f, 9, 2.4f, 2, 3);
                for (int i = 0; i < 3; i++)
                    b.Box(species == 2 ? Ice : Steel, s * 7.7f, -4.8f - i * 1.25f, 11.9f, 3.7f, 1, 1.5f);
            }
        }

        static void Human(Blocks b, Blocks glow, int face, int feature, Color skin, Color suit, Color trim)
        {
            Color hair = feature == 0 ? Rgb(0x542b30) : feature == 1 ? Rgb(0x9c442b) : Rgb(0xcad9ed);
            Color brow = feature == 2 ? Steel : Shade(hair);
            Color cheek = Color.Lerp(skin, Rgb(0xff536a), .45f);
            b.Box(skin, 0, 6, -2, 17, 10, 13);
            b.Box(skin, 0, 1, -1.5f, 14, 2, 11);
            b.Box(Shade(hair), 0, 6.5f, -8, 17.5f, 9.5f, 3.5f);
            b.Box(hair, 0, 10.5f, -2, 18, 3, 14);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(hair, 8 * s, 8.5f, 0, 2, 5, 11.5f);
                b.Box(cheek, 6 * s, 3.6f, 4.6f, 2, 1, .7f);
                b.Box(brow, 4 * s, 8.6f, 4.6f, 3.5f, 1, 1);
                if (face == 1 && s == 1)
                {
                    b.Box(Ink, 4, 6, 4.9f, 4, 1, 1);
                    b.Box(Ink, 5.5f, 6.7f, 4.9f, 1, 1, .9f);
                }
                else
                {
                    if (face == 2) b.Box(Rubber, 4 * s, 5.8f, 4.9f, 6.5f, 4.7f, 1);
                    b.Box(White, 4 * s, 5.8f, 5, 4.4f, 3.2f, 1.6f);
                    b.Box(Ink, 3.6f * s, 5.8f, 5.9f, 2.7f, 3.4f, .7f);
                    glow.Box(White, 3.6f * s + .5f, 6.6f, 6.3f, 1.1f, 1.1f, .6f);
                }
                // Two-tone flight headset with padded ear cups.
                b.Box(Rubber, s * 9, 5.5f, -2.5f, 2.5f, 7, 7);
                b.Box(suit, s * 10, 5.7f, -2.5f, 2.4f, 6, 6);
                b.Box(trim, s * 11, 5.7f, -2.5f, 1.4f, 4, 4);
                b.Box(Rubber, s * 11.7f, 5.7f, -2.5f, .8f, 2, 2);
            }
            if (face == 2) b.Box(Rubber, 0, 6, 5, 2, 1, 1);
            b.Box(Ink, 0, 2.2f, 4.8f, 4, 1.5f, 1);
            b.Box(White, 0, 2.6f, 5.4f, 3, .7f, .5f);
            b.Box(Ink, 2.2f, 2.9f, 4.8f, 1, 1, 1);
            b.Box(Steel, -9, 3.5f, 3, 1.2f, 1.3f, 9);
            b.Box(Steel, -7, 3, 7, 4, 1.2f, 1.2f);
            b.Box(Ink, -5, 3, 7, 2.5f, 2, 2);
            glow.Box(Led, -5, 3, 8, 1, .8f, .6f);
            switch (feature)
            {
                case 0:
                    b.Box(hair, 1, 12, -1, 13, 3, 11);
                    b.Box(hair, -2, 11, 4.5f, 12, 3, 3);
                    b.Box(hair, -5.5f, 9.6f, 5, 4, 2, 3);
                    b.Box(Light(hair), 2, 13.4f, 1, 6, .8f, 6);
                    b.Box(hair, 6.5f, 10.3f, 4, 4, 2.8f, 3);
                    break;
                case 1:
                    b.Box(hair, 0, 11, 4.8f, 15, 3, 2);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        b.Box(trim, s * 8, 11.5f, -3, 5, 2, 5);
                        b.Box(hair, s * 9.5f, 13, -3, 6, 3.5f, 6);
                        b.Box(hair, s * 9.5f, 14.8f, -3, 4, 1.5f, 4);
                        b.Box(Light(hair), s * 9.5f, 13.6f, 0, 3, .8f, 1);
                    }
                    break;
                case 2:
                    b.Box(brow, 0, 10, -2, 18.5f, 3, 14.5f);
                    b.Box(hair, 0, 12, -2, 7, 4, 16);
                    b.Box(White, 0, 14, -1, 4.5f, 2.5f, 11);
                    b.Box(trim, 0, 12.5f, 6, 3, 1, 1);
                    break;
            }
        }

        static void Alien(Blocks b, Blocks glow, int face, int feature, Color skin, Color suit, Color trim)
        {
            // Broad brow tapering to a little contrasting muzzle, swept fin ears
            // and oversized, dark pools for eyes. Even the back has markings.
            Color belly = Color.Lerp(skin, White, .64f);
            b.Box(skin, 0, 7, -2, 19, 8, 13);
            b.Box(skin, 0, 10.6f, -2, 15, 2.5f, 10);
            b.Box(skin, 0, 3.5f, -2, 16, 4, 12);
            b.Box(belly, 0, 1.5f, -.5f, 11, 3, 10);
            b.Box(belly, 0, 2.8f, 4, 7, 2, 2);
            b.Box(Ink, 0, 2.3f, 5, 2.5f, 1.3f, 1);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(Ink, 1.6f * s, 3, 5, 1, 1, 1);
                b.Box(Shade(skin), s * 10, 7, -3, 3, 4, 5);
                b.Box(skin, s * 12, 8, -4, 3, 3, 5);
                b.Box(skin, s * 14, 9.5f, -5, 2, 2, 4);
                b.Box(belly, s * 11.5f, 7.7f, -1, 3, 1.5f, 2);
                b.Box(suit, s * 11.7f, 6, -2.5f, 2, 2.5f, 4.5f);
                b.Box(trim, s * 12, 5, -2, 1.5f, 1.5f, 2);
                b.Box(belly, s * 6, 8.5f, -8.5f, 2.5f, 2, 1);
                b.Box(belly, s * 3, 7, -8.5f, 1.5f, 1.5f, 1);
                b.Box(Shade(skin), s * 6.5f, 3, 4.3f, 2.5f, 1.3f, 1);
                float x = 5 * s;
                b.Box(Ink, x, 6.7f, 4.8f, 5, 6, 1.6f);
                b.Box(Ink, x, 6.7f, 4.7f, 6.5f, 4, 1.5f);
                if (face == 2)
                {
                    glow.Box(trim, x, 6.7f, 5.8f, 1.5f, 4.6f, 1);
                    glow.Box(trim, x, 6.7f, 5.7f, 4, 1.5f, 1);
                    glow.Box(White, x, 6.7f, 6.3f, 1.6f, 1.6f, .6f);
                }
                else
                {
                    b.Box(Shade(skin), x, 5, 5.6f, 3.5f, 1, .7f);
                    glow.Box(White, x + .8f, 7.7f, 5.8f, 2, 2, 1);
                    glow.Box(belly, x - 1, 6, 5.8f, 1, 1, 1);
                }
            }
            if (face == 1)
            {
                b.Box(Ink, 0, 9.4f, 5, 4, 4, 1.5f);
                glow.Box(trim, 0, 9.5f, 6, 1.6f, 2.5f, .8f);
                glow.Box(White, .7f, 10, 6.4f, 1, 1, .6f);
            }
            if (feature == 2)
            {
                b.Box(Shade(skin), 0, 12, -2, 4, 3, 12);
                b.Box(trim, 0, 14, -3, 2.5f, 3, 8);
                b.Box(Shade(skin), 0, 10, -9, 3, 5, 3);
                b.Box(trim, 0, 8.5f, -10, 2, 5, 3);
            }
            else for (int s = -1; s <= 1; s += 2)
            {
                if (feature == 0)
                {
                    b.Box(Shade(skin), s * 5, 12, -2, 1.5f, 3, 2);
                    b.Box(Shade(skin), s * 6.5f, 13.5f, -2, 2, 1.5f, 2);
                    b.Box(trim, s * 8, 14.3f, -2, 3, 3, 3);
                    glow.Box(White, s * 8, 14.5f, -.4f, 1.5f, 1.5f, .7f);
                }
                else
                {
                    b.Box(skin, s * 7, 12.5f, -3, 3, 5, 4);
                    b.Box(trim, s * 7, 15, -3, 3.5f, 1.5f, 4.5f);
                    b.Box(skin, s * 10, 12, -3, 4, 2, 3);
                    b.Box(trim, s * 11, 13.5f, -3, 2.5f, 2, 3.5f);
                    b.Box(belly, s * 4, 12.5f, 0, 2, 3, 2);
                }
            }
        }

        static void Robot(Blocks b, Blocks glow, int face, int feature, Color shell, Color suit, Color trim)
        {
            // Squared CRT, recessed dark bezel, rear vents and bright readout.
            b.Box(suit, 0, 6, -3, 19, 11, 13);
            b.Box(shell, 0, 6.5f, -1, 20, 11, 12);
            b.Box(shell, 0, 12, -1, 16, 1.6f, 10);
            b.Box(Shade(shell), 0, 1, 0, 16, 2, 9);
            b.Box(Rubber, 0, 6.5f, 5, 18, 10, 2);
            b.Box(Ink, 0, 6.5f, 6, 16.5f, 8.5f, 1);
            b.Box(trim, 0, 12.2f, 4, 6, 1.5f, 2.5f);
            b.Box(shell, 0, 6, -9.5f, 14, 8, 1.5f);
            for (int i = 0; i < 3; i++) b.Box(Rubber, 0, 4 + 2 * i, -10.2f, 9, 1, .8f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(Rubber, s * 10, 6, -2, 2, 7, 7);
                b.Box(trim, s * 11, 6, -2, 1.5f, 5, 5);
                b.Box(suit, s * 11.8f, 6, -2, 1, 3, 3);
                if (feature == 1)
                {
                    b.Box(suit, s * 7, 12.5f, -.5f, 6.5f, 3, 6);
                    b.Box(suit, s * 8.5f, 14.5f, -.5f, 3, 2, 6);
                    b.Box(trim, s * 7.5f, 13, 2.6f, 2, 1.5f, 1);
                }
                if (feature == 2)
                {
                    b.Box(suit, s * 12, 7, -2, 4, 8.5f, 6);
                    b.Box(shell, s * 13, 7, -2, 3, 7, 8);
                    b.Box(Ink, s * 14.5f, 7, -2, 1, 5, 6);
                    glow.Box(trim, s * 15, 7, -2, .7f, 3, 3);
                    b.Box(trim, s * 13, 7, 2, 1.6f, 4, 1);
                }
                if (face == 0)
                {
                    glow.Box(Led, s * 4.5f, 7.5f, 6.6f, 2.5f, 4.5f, .9f);
                    glow.Box(White, s * 4.5f, 8.4f, 7.1f, 1.3f, 1.6f, .5f);
                }
                if (face == 2)
                {
                    Color pink = Rgb(0xff5784);
                    float x = 4.5f * s;
                    glow.Box(pink, x + 1.7f, 9, 6.6f, 2.2f, 1.5f, .8f);
                    glow.Box(pink, x - 1.7f, 9, 6.6f, 2.2f, 1.5f, .8f);
                    glow.Box(pink, x, 7.9f, 6.7f, 5.6f, 1.6f, .8f);
                    glow.Box(pink, x, 6.5f, 6.7f, 3.6f, 1.2f, .8f);
                    glow.Box(pink, x, 5.3f, 6.7f, 1.6f, 1.2f, .8f);
                }
            }
            if (feature == 0)
            {
                b.Box(Rubber, -7, 12.5f, -5, 1.5f, 4, 2.5f);
                b.Box(trim, -7, 14.6f, -5, 3, 2.5f, 3);
                glow.Box(White, -7, 14.6f, -3.5f, 1.5f, 1, .6f);
            }
            if (face == 1)
            {
                glow.Box(trim, 0, 6.5f, 6.6f, 14, 1.5f, .8f);
                b.Box(Steel, 0, 6.5f, 7, 7, 7, 1.5f);
                b.Box(Ink, 0, 6.5f, 7.7f, 5.5f, 5.5f, .8f);
                glow.Box(trim, 0, 6.5f, 8.3f, 3.5f, 4, .8f);
                glow.Box(White, .6f, 7.5f, 8.8f, 1.4f, 1.3f, .6f);
            }
            else
            {
                glow.Box(Led, 0, 3.7f, 6.7f, 3, 1.1f, .8f);
                glow.Box(Led, 2, 4.7f, 6.7f, 1, 1.1f, .8f);
                glow.Box(Led, -2, 4.7f, 6.7f, 1, 1.1f, .8f);
            }
        }
    }
}
