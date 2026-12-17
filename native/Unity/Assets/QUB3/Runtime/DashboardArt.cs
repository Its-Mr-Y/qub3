using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Tiny desk sculptures. Coordinates below are hundredths of a toy height, +Z towards
    // the viewer. Each rigid part has ONE opaque batch, including its trim and lettering.
    public static class DashboardArt
    {
        const int Bright = 0x1000000; // Enamel lights keep their full colour on every facet.
        const int Gold = 0xffbd50, Mint = 0x88fff0, Cyan = 0x38f2ff, Pink = 0xff3be8;
        const int Ink = 0x182037, Steel = 0x506683, Pearl = 0xfff4cd;
        const float Pivot = 10, Waist = 54;

        // Release the returned hierarchy with OwnedUnityResources.Release. Never clone
        // or re-capture its meshes, or change the render queue on the shared material.
        public static GameObject Build(Transform parent, string id)
        {
            var foot = new Enamel();
            var spring = new Enamel(Pivot);
            Enamel hips = null;
            switch (id)
            {
                case "crumbpod": Crumbpod(foot, spring); break;
                case "whale": Whale(foot, spring); break;
                case "hub": Hub(foot, spring); break;
                case "hula":
                    hips = new Enamel(Waist);
                    Hula(foot, spring, hips);
                    break;
                default: return null;
            }

            var root = new GameObject("Dashboard " + id);
            // Register ownership while active, even if we're about to be parented to a hidden deck.
            var owner = root.AddComponent<OwnedUnityResources>();
            try
            {
                if (parent) root.layer = parent.gameObject.layer;
                foot.Attach(root.transform, "Plinth", 0);
                var joint = spring.Attach(root.transform, "Spring", Pivot);
                hips?.Attach(joint, "Hips", Waist - Pivot);
                owner.CaptureMeshes();
                root.transform.SetParent(parent, false);
                return root;
            }
            catch
            {
                owner.CaptureMeshes();
                OwnedUnityResources.Release(root);
                throw;
            }
        }

        // Faceted key/fill painted into vertex colours: still legible in a dark sector,
        // in the cockpit overlay and in a preview without a world lighting rig.
        sealed class Enamel
        {
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Vector3> normals = new List<Vector3>();
            readonly List<Color32> colours = new List<Color32>();
            readonly List<int> indices = new List<int>();
            readonly float pivot;
            Vector3 offset;
            Quaternion pose = Quaternion.identity;

            public Enamel(float pivot = 0) => this.pivot = pivot;

            public void Pose(Vector3 position, Quaternion rotation)
            {
                offset = position;
                pose = rotation;
            }

            public Transform Attach(Transform parent, string name, float y)
            {
                var part = new GameObject(name) { layer = parent.gameObject.layer };
                part.transform.SetParent(parent, false);
                part.transform.localPosition = Vector3.up * (y * .01f);
                var filter = part.AddComponent<MeshFilter>();
                var mesh = new Mesh { name = "Dashboard " + name };
                filter.sharedMesh = mesh;
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetColors(colours);
                mesh.SetTriangles(indices, 0);
                var renderer = part.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = OriginalArt.Glow;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                return part.transform;
            }

            void Vertex(Vector3 p, Vector3 normal, int rgb)
            {
                var n = pose * normal;
                normals.Add(n);
                float light = (rgb & Bright) != 0 ? 1 : .825f + .24f * n.y + .15f * n.z - .10f * n.x;
                float k = light / 255f;
                colours.Add(new Color(((rgb >> 16) & 255) * k, ((rgb >> 8) & 255) * k, (rgb & 255) * k));
                points.Add((offset + pose * p - Vector3.up * pivot) * .01f);
            }

            void Triangle(int a, int b, int c)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
            }

            void Quad(int rgb, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                int i = points.Count;
                Vertex(a, n, rgb); Vertex(b, n, rgb); Vertex(c, n, rgb); Vertex(d, n, rgb);
                Triangle(i, i + 1, i + 2);
                Triangle(i, i + 2, i + 3);
            }

            public void Box(int rgb, float x, float y, float z, float w, float h, float d, Quaternion? tilt = null)
            {
                var center = new Vector3(x, y, z);
                var q = tilt ?? Quaternion.identity;
                var a = q * Vector3.right * (w * .5f);
                var b = q * Vector3.up * (h * .5f);
                var c = q * Vector3.forward * (d * .5f);
                void Face(Vector3 axis, Vector3 u, Vector3 v)
                {
                    Vector3 p = center + axis;
                    Quad(rgb, p - u - v, p + u - v, p + u + v, p - u + v, axis.normalized);
                }
                Face(a, b, c); Face(-a, c, b);
                Face(b, c, a); Face(-b, a, c);
                Face(c, a, b); Face(-c, b, a);
            }

            public void Bar(int rgb, Vector3 start, Vector3 end, float w, float d)
            {
                var mid = (end + start) * .5f;
                var delta = end - start;
                Box(rgb, mid.x, mid.y, mid.z, w, delta.magnitude + .35f, d,
                    Quaternion.FromToRotation(Vector3.up, delta));
            }

            public void Disc(int rgb, float x, float y, float z, float radius, float height, int sides = 12)
            {
                Vector3 bottom = new Vector3(x, y - height * .5f, z);
                Vector3 rise = Vector3.up * height;
                Vector3 Edge(int i)
                {
                    float angle = (i - .5f) * 2 * Mathf.PI / sides;
                    return new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle)) * radius;
                }
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = Edge(i), b = Edge(i + 1);
                    Quad(rgb, bottom + a, bottom + b, bottom + b + rise, bottom + a + rise, (a + b).normalized);
                    int j = points.Count;
                    Vertex(bottom, Vector3.down, rgb);
                    Vertex(bottom + b, Vector3.down, rgb);
                    Vertex(bottom + a, Vector3.down, rgb);
                    Vertex(bottom + rise, Vector3.up, rgb);
                    Vertex(bottom + rise + a, Vector3.up, rgb);
                    Vertex(bottom + rise + b, Vector3.up, rgb);
                    Triangle(j, j + 1, j + 2);
                    Triangle(j + 3, j + 4, j + 5);
                }
            }

            // Append the actual 696 triangles, five shades and source normals in one batch.
            // QCR1 is already nose +Z: unlike CreatureArt we need no reflection. No live fish
            // instance, template lease or shared fish material in the dashboard hierarchy.
            public void SeedFish(float size)
            {
                const string key = "haven_crumbpod";
                var palette = CreatureArt.Catalog["models"][key]["palette"];
                var data = Resources.Load<TextAsset>("OriginalCreatures/" + key);
                using (var r = new BinaryReader(new MemoryStream(data.bytes, false)))
                {
                    Vector3 Read() => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    if (new string(r.ReadChars(4)) != "QCR1")
                        throw new InvalidDataException("Unexpected Crumbpod geometry");
                    int shades = r.ReadInt32();
                    if (shades < 1 || shades > 10)
                        throw new InvalidDataException("Unexpected Crumbpod palette");
                    for (int i = 0; i < shades; i++)
                    {
                        string shade = ((char)r.ReadByte()).ToString();
                        var rgb = System.Convert.ToInt32(((string)palette[shade]).Substring(1), 16);
                        int count = r.ReadInt32();
                        if (count < 3 || count % 3 != 0 || count > 65535 - points.Count ||
                            count * 24L > r.BaseStream.Length - r.BaseStream.Position)
                            throw new InvalidDataException("Invalid Crumbpod shade");
                        var vertices = new Vector3[count];
                        for (int v = 0; v < count; v++) vertices[v] = Read() * size;
                        for (int v = 0; v < count; v++)
                        {
                            indices.Add(points.Count);
                            Vertex(vertices[v], Read(), rgb);
                        }
                    }
                }
            }
        }

        // Matching stepped sockets tie the set together; the top of each is a tiny scene.
        static void Plinth(Enamel p, float r, int rim, int deck)
        {
            p.Disc(Ink, 0, 1.5f, 0, r, 3);
            p.Disc(rim, 0, 4, 0, r - 1, 2);
            p.Disc(0x293454, 0, 6, 0, r, 2);
            p.Disc(deck, 0, 8.5f, 0, r - 2, 3);
        }

        static void Crumbpod(Enamel p, Enamel s)
        {
            Plinth(p, 39, Gold, 0x239ea2);
            p.Disc(0x72e4c8, 0, 10.5f, 0, 30, 1);
            p.Disc(0xeebd77, 0, 11.5f, 0, 25, 1);
            // Reef garden: fans of kelp, branching coral, bubbles and a pearl in a clam.
            for (int i = -1; i <= 1; i++)
            {
                float x = 24 + i * 4;
                p.Bar(i == 0 ? 0xa1dd66 : 0x20af86, new Vector3(x, 10, -5),
                    new Vector3(x + 4 * i, i == 0 ? 28 : 22, -9), 4, 3);
            }
            p.Box(0xff7756, -22, 18, -6, 5, 16, 5);
            p.Box(0xff9977, -25, 17, -6, 13, 4, 4);
            p.Box(0xff9977, -30, 20, -6, 4.5f, 9, 4.5f);
            p.Box(0xffbeb0, -22, 27, -6, 5, 3, 5);
            p.Box(0xf69399, 11, 13, 20, 12, 3, 7);
            p.Box(0xffb698, 11, 16, 17, 11, 6, 3, Quaternion.Euler(-24, 0, 0));
            p.Box(Pearl, 11, 16, 21, 4, 4, 4);
            p.Box(0xd8fff6, -16, 14, 15, 5, 5, 5);
            p.Box(0x85e5ed, -11, 18, 17, 3, 3, 3);
            s.Disc(Ink, 0, 24, 0, 6, 28, 8);
            for (int i = 0; i < 4; i++)
                s.Disc(i % 2 == 0 ? Gold : Pearl, 0, 15 + i * 5, 0, 9, 2.8f, 8);
            s.Disc(0xca7747, 0, 35, 0, 12, 5, 8);
            s.Pose(new Vector3(0, 65, 0), Quaternion.Euler(-7, 0, 0));
            s.SeedFish(11);
        }

        // Retired Hub whale, after the archived f4134320 model. Lift the fluke in a
        // breaching pose so its silhouette reads separately from the swept fins.
        static void Whale(Enamel p, Enamel s)
        {
            const int Deep = 0x20364f, Blue = 0x2a4765, Flank = 0x385c76, Tide = 0x4d788a;
            const int Foam = 0xb5e6d8, Belly = 0xdfd7be, Socket = 0x122237;
            Plinth(p, 41, Mint, 0x334077);
            // A curling turquoise wave rising from a star-studded sea.
            p.Disc(0x285584, 0, 10.5f, 0, 34, 1);
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2 / 7;
                float x = 29 * Mathf.Sin(a), z = 29 * Mathf.Cos(a);
                p.Box(i % 2 == 0 ? Gold : Mint, x, 11.5f, z, 5, 1.4f, 2);
                p.Box(Pearl, x, 11.6f, z, 1.7f, 1.5f, 5);
            }
            s.Box(0x305fab, 0, 14, 0, 41, 9, 26);
            s.Box(0x258ec0, -4, 21, 0, 30, 9, 21);
            s.Box(0x31bdcd, -4, 30, 0, 23, 10, 17);
            s.Box(0x55ddd8, 1, 38, 0, 23, 8, 15);
            s.Box(Foam, 4, 44, 0, 17, 9, 14);
            s.Box(Mint, 14, 36, 0, 8, 9, 10);
            s.Box(Foam, 19, 32, 0, 6, 6, 7);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Foam, side * 16, 19, 10, 10, 6, 7);
                s.Box(Mint, side * 23, 22, 7, 6, 5, 5);
                s.Box(Mint, side * 29, 28, 5, 3, 4, 3);
            }

            s.Pose(new Vector3(0, 64, 0), Quaternion.Euler(0, 63, 0));
            // Stepped cross-sections: broad crown, long tapered peduncle, cream throat.
            void Slice(float from, float to, float y, float w, float h)
            {
                float z = (from + to) * .5f, d = to - from;
                s.Box(Deep, 0, y + .88f * h, z, 1.10f * w, .24f * h, d);
                s.Box(Blue, 0, y + .60f * h, z, 1.65f * w, .32f * h, d);
                s.Box(Flank, 0, y + .14f * h, z, 2 * w, .60f * h, d);
                s.Box(z > 26 ? Socket : Tide, 0, y - .235f * h, z, 1.97f * w, .15f * h, d);
                s.Box(z > 0 ? Belly : 0xb1c1bb, 0, y - .51f * h, z, 1.84f * w, .40f * h, d);
                s.Box(Belly, 0, y - .855f * h, z, 1.28f * w, .29f * h, d);
                if (z > 0)
                    for (int i = -2; i <= 2; i++)
                        s.Box(0x789ba4, i * w * .26f, y - h, z, 1, 1, d);
                if (z < -34 || z > 48) return;
                for (int side = -1; side <= 1; side += 2)
                {
                    s.Box(0x77b9ba | Bright, side * w, y + .5f, z, 1, 1.6f, 2.8f);
                    if (z > -15)
                        s.Box(Foam | Bright, side * .83f * w, y + h * .57f, z - 2, 1, 1.5f, 1.6f);
                }
            }
            Slice(-48, -41, 20, 4, 4);
            Slice(-41, -35, 16, 5, 5);
            Slice(-35, -29, 11, 7, 7);
            Slice(-29, -22, 7, 9, 9);
            Slice(-22, -14, 4, 12, 11);
            Slice(-14, -5, 1, 15, 14);
            Slice(-5, 7, 0, 18, 17);
            Slice(7, 20, 0, 20, 18);
            Slice(20, 30, 1, 21, 17);
            Slice(30, 40, 2, 21, 15);
            Slice(40, 49, 3, 19, 13);
            Slice(49, 56, 4, 16, 10);
            Slice(56, 62, 4, 11, 7);
            Slice(62, 66, 4, 6, 4);
            // Low dorsal keel and paired blowholes on the lighter saddle.
            s.Box(Blue, 0, 17, -21, 4, 8, 11);
            s.Box(Deep, 0, 23, -24, 3, 5, 5);
            s.Box(Tide, 0, 18, 29, 10, 2, 8);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Socket, side * 2, 19, 29, 2, 1, 4);
                for (int i = 0; i < 3; i++)
                    s.Box(Tide, side * (9 - i * 2), 15 - i * 2, 42 + i * 7, 2, 3, 3);
                // Stepped fork and cream trailing edge, raised to clear the back in profile.
                for (int i = 0; i < 6; i++)
                {
                    float x = side * (2 + i * 4), y = 21 + i * 2;
                    float z = -48 - i * 2.8f, d = i == 5 ? 7 : 13;
                    s.Box(i < 3 ? Flank : Tide, x, y, z, 4, 4, d);
                    s.Box(Belly, x, y, z - d * .5f, 4, 3, 2);
                }
                // Long down-swept paddles with the source's pale leading edge.
                for (int i = 0; i < 6; i++)
                {
                    float x = side * (19 + i * 3.5f), y = -4 - i * 2.15f, z = 12 - i * (3 + .5f * i);
                    float d = 16 - 1.6f * i;
                    s.Box(i < 3 ? Tide : 0x789ba4, x, y, z, 4, 4, d);
                    s.Box(Belly, x, y - 1, z + d * .5f, 4, 4, 2.5f);
                }
                // Broad mint eye, dark button pupil and a catchlight.
                s.Box(Socket, side * 21, 4, 35, 4, 11, 13);
                s.Box(Mint | Bright, side * 23, 4.5f, 35.5f, 2, 8, 10);
                s.Box(Socket, side * 24, 4.5f, 36, 1.5f, 5, 5);
                s.Box(0xffffff | Bright, side * 25, 6, 37, 1, 2, 2);
            }
        }

        // 1040 : 660 outer/opening proportion, all twelve beams and eight armoured
        // nodes. Leave the middle open right through the four side faces.
        static void Hub(Enamel p, Enamel s)
        {
            const int Hull = 0x364154, Cap = 0x576889, Violet = 0x9b68ff;
            const float C = 24.5f, Y = 49;
            Plinth(p, 43, Cyan, Hull);
            p.Disc(Ink, 0, 10.5f, 0, 37, 1);
            s.Disc(Steel, 0, 12, 0, 26, 4, 8);
            s.Disc(Cyan, 0, 15, 0, 25, 2, 8);
            s.Disc(Ink, 0, 17.5f, 0, 29, 3, 8);
            for (int i = 0; i < 4; i++)
            {
                var yaw = Quaternion.Euler(0, i * 90, 0);
                p.Pose(Vector3.zero, yaw);
                s.Pose(Vector3.zero, yaw);
                s.Box(Hull, C, Y, C, 11, 38, 11);
                s.Box(Cyan | Bright, C - 4, Y, 30, 1.4f, 38, 1);
                s.Box(Violet | Bright, C + 4, Y, 30, 1, 38, 1);
                s.Box(Cyan | Bright, -C + 4, Y, 30, 1.4f, 38, 1);
                p.Box(Ink, 0, 9, 40, 15, 4, 3);
                for (int j = -1; j <= 1; j++)
                {
                    p.Box(Gold, j * 4, 9, 42, 2, 3, 1.5f, Quaternion.Euler(0, 0, -25));
                    s.Box(Cap, C, Y + j * 10, C, 12.6f, 2, 12.6f);
                    s.Box(Gold | Bright, C, Y + 4 + j * 10, 30, 2, 2, 1);
                }
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    float y = Y + sign * C;
                    s.Box(Hull, 0, y, C, 38, 11, 11);
                    s.Box(Cyan | Bright, 0, y - sign * 4, 30, 38, 1.5f, 1);
                    s.Box(Pink | Bright, 0, y + sign * 4, 30, 38, 1, 1);
                    s.Box(Violet | Bright, 0, y + sign * 5.5f, C - 4, 38, 1, 1.5f);
                    // Recessed holo boards, windows and raised armour collars.
                    s.Box(Ink, 0, y, 30, 15, 5, 1);
                    s.Box(sign > 0 ? Mint : Gold, -2, y, 31, 8, 2.4f, 1);
                    s.Box(Pink, 5, y, 31, 2, 2.4f, 1);
                    for (int j = -1; j <= 1; j += 2)
                    {
                        s.Box(Cap, j * 10, y, C, 2, 12.6f, 12.6f);
                        s.Box(Pearl, j * 15, y, 30, 5, 1.5f, 1);
                    }
                    s.Box(Ink, C, y, C, 12.5f, 12.5f, 12.5f);
                    s.Box(Cap, C, y, C, 13, 9, 13);
                    s.Box(Cyan | Bright, C, y, 31, 4, 4, 1, Quaternion.Euler(0, 0, 45));
                }
                s.Box(Steel, C, 81, C, 2.5f, 4, 2.5f);
                s.Box(0xff5363 | Bright, C, 84, C, 3, 2.5f, 3);
            }
            // Freeze the six floating docks at staggered heights; keep the nearest
            // pair either side of the window, rather than across the fly-through.
            s.Pose(Vector3.zero, Quaternion.identity);
            for (int i = 0; i < 6; i++)
            {
                float angle = (i + .5f) * Mathf.PI / 3;
                float x = 57 * Mathf.Sin(angle), z = 57 * Mathf.Cos(angle);
                float y = Y + 10 * Mathf.Sin(2 * angle);
                int rim = i % 3 == 0 ? Cyan : i % 3 == 1 ? Violet : Pink;
                s.Disc(Ink, x, y - 3, z, 8, 3);
                s.Disc(rim | Bright, x, y - 1, z, 11, 2);
                s.Disc(Hull, x, y + .5f, z, 10, 1);
                s.Disc(Cyan, x, y + 1.15f, z, 6, .4f);
                s.Disc(Ink, x, y + 1.5f, z, 5, .5f);
                s.Box(Gold, x, y + 2, z, 4, 1, 2);
                s.Box(Gold | Bright, x + 8, y + 2, z, 1.5f, 3, 1.5f);
            }
            // Two-sided block neon, no canvas, font asset or billboard behaviour.
            s.Box(Ink, 0, 94, 0, 43, 13, 3);
            s.Box(Cyan, 0, 100.5f, 0, 44, 1, 4);
            s.Box(Pink, 0, 87.5f, 0, 44, 1, 4);
            string[] rows =
            {
                " QQ   U  U BBB  3333",
                "Q  Q  U  U B  B    3",
                "Q  Q  U  U BBB   333",
                "Q QQ  U  U B  B    3",
                " QQQ   UU  BBB  3333",
            };
            for (int j = 0; j < rows.Length; j++)
            for (int i = 0; i < rows[j].Length; i++)
            {
                char ch = rows[j][i];
                if (ch == ' ') continue;
                int neon = ch == 'Q' ? Cyan : ch == 'U' ? 0x8de5ff : ch == 'B' ? 0xd69fff : 0xff69dc;
                for (int side = -1; side <= 1; side += 2)
                    s.Box(neon | Bright, side * (19 - i * 2), 98 - j * 2, side * 1.9f, 2, 2, 1);
            }
        }

        const int Coral = 0xfd4c52, Marigold = 0xffac22, Leaf = 0x399658;

        static void Blossom(Enamel part, float x, float y, float z, float r, int petals)
        {
            for (int i = 0; i < 5; i++)
            {
                var q = Quaternion.Euler(0, 0, 72 * i);
                var pos = q * Vector3.up * (.55f * r);
                part.Box(petals, x + pos.x, y + pos.y, z, .63f * r, .92f * r, .45f * r, q);
            }
            part.Box(Marigold, x, y, z + .25f * r, .75f * r, .75f * r, .4f * r);
        }

        static void Hula(Enamel p, Enamel s, Enamel hips)
        {
            const int Skin = 0xd78352, Light = 0xe99b65, Shade = 0xb05a3c;
            const int Hair = 0x321d2a, Chestnut = 0x532e33, Rouge = 0xbb303d;
            // Carved koa-coloured stand. Feet and calves stay planted below the free hem.
            Plinth(p, 34, Gold, 0x9d4b34);
            p.Disc(0xde9050, 0, 10.5f, 0, 28, 1);
            p.Disc(0xf6bd71, 0, 11.5f, 0, 21, 1);
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * 7, z = side * 2;
                p.Box(Skin, x, 13.5f, z + 2, 6, 3, 9, Quaternion.Euler(0, side * 15, 0));
                p.Bar(Light, new Vector3(x, 14, z), new Vector3(x + 1, 33, z), 5, 5);
                p.Box(Leaf, x, 17, z, 6.5f, 3, 6.5f);
                p.Box(Pearl, x, 18, z + 3, 3, 2.5f, 2);
                p.Bar(Leaf, new Vector3(0, 9, 31), new Vector3(side * 12, 12, 29), 3.5f, 3);
                p.Bar(0x85c541, new Vector3(0, 9, 31), new Vector3(side * 7, 16, 29), 3, 3);
            }
            Blossom(p, 0, 10, 32, 5, Coral);

            // Long, layered grass blades, with a darker stepped petticoat behind the fringe.
            hips.Disc(0x235345, 0, 46, 0, 11, 14);
            hips.Disc(0x2c7751, 0, 37, 0, 14, 9);
            hips.Disc(0x338952, 0, 31, 0, 16, 5);
            for (int i = 0; i < 28; i++)
            {
                float angle = i * 360f / 28;
                hips.Pose(Vector3.zero, Quaternion.Euler(0, angle, 0));
                float tip = 24 + i * 7 % 5;
                int blade = i % 3 == 0 ? 0xb9da4b : i % 3 == 1 ? 0x509d39 : 0x82c443;
                hips.Bar(blade, new Vector3(0, 53, 8.5f), new Vector3(1, tip, 19), 3.4f, 2);
                if (i % 2 == 0)
                    hips.Bar(0xd3e860, new Vector3(0, 52, 10), new Vector3(-1, tip + 7, 17), 1.8f, 2);
            }
            hips.Pose(Vector3.zero, Quaternion.identity);
            hips.Disc(Rouge, 0, 53, 0, 11, 5);
            hips.Disc(Coral, 0, 54, 0, 11.3f, 2);
            hips.Bar(Rouge, new Vector3(8, 53, 7), new Vector3(13, 42, 10), 4, 2);
            hips.Bar(Coral, new Vector3(7, 52, 8), new Vector3(7, 44, 13), 3, 2);
            Blossom(hips, 8, 53, 9, 4.5f, Pearl);

            // Adult dancer in a coral blouse; one arm sweeping out, the other curved
            // across her waist. Bracelets and a lei of yellow and cream plumeria.
            s.Box(Rouge, 0, 59, 0, 14, 12, 10);
            s.Box(Coral, 0, 66, 0, 17, 10, 12);
            s.Box(Skin, 0, 72, 0, 21, 5, 10);
            s.Box(Shade, 0, 76, 0, 6, 9, 6);
            s.Bar(Skin, new Vector3(10, 72, 0), new Vector3(22, 68, 2), 5, 5);
            s.Bar(Light, new Vector3(21, 68, 2), new Vector3(33, 77, 5), 4, 4);
            s.Bar(Light, new Vector3(32, 77, 5), new Vector3(40, 79, 6), 3, 4);
            s.Box(Skin, 35, 79, 4, 2, 3, 2);
            s.Bar(Skin, new Vector3(-10, 72, 0), new Vector3(-19, 62, 2), 5, 5);
            s.Bar(Light, new Vector3(-19, 62, 2), new Vector3(-8, 61, 10), 4, 4);
            s.Bar(Light, new Vector3(-9, 61, 10), new Vector3(-1, 63, 11), 3, 4);
            s.Box(Skin, -5, 63, 13, 3, 2, 2);
            s.Box(Leaf, 31, 76, 5, 4, 5, 5, Quaternion.Euler(0, 0, 35));
            s.Box(Leaf, -10, 61, 9, 4, 5, 5, Quaternion.Euler(0, -35, 0));
            Blossom(s, 31, 76, 8, 2.5f, Coral);
            Blossom(s, -10, 61, 12, 2.5f, Coral);
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Coral, side * 10, 70, 0, 6, 6, 9, Quaternion.Euler(0, 0, -side * 20));
                for (int j = 1; j <= 5; j++)
                {
                    float x = side * (j == 5 ? 7.5f : j * 2), y = 65 + j * 2, z = j < 4 ? 8 : 5;
                    s.Box(j % 2 == 0 ? Marigold : Pearl, x, y, z, 3.7f, 3.7f, 3.5f,
                        Quaternion.Euler(0, 0, side * j * 15));
                }
            }
            Blossom(s, 0, 65.5f, 9, 2.8f, Gold);

            // Swept waves down her back; the head turns towards the raised hand.
            s.Box(Hair, -2, 77, -6, 18, 24, 9);
            s.Bar(Chestnut, new Vector3(-8, 83, -9), new Vector3(-13, 62, -7), 7, 6);
            s.Bar(Hair, new Vector3(-14, 65, -7), new Vector3(-10, 58, -7), 5, 6);
            s.Bar(Chestnut, new Vector3(6, 82, -10), new Vector3(4, 67, -8), 5, 5);
            s.Box(Hair, -2, 64, -9, 10, 8, 5);
            s.Pose(new Vector3(0, 87, .5f), Quaternion.Euler(-5, 10, -5));
            s.Box(Hair, 0, 2, -2, 18, 17, 15);
            s.Box(Chestnut, 0, 10, -1, 14, 3, 12);
            s.Box(Light, 0, 0, 2, 15, 13, 12);
            s.Box(Skin, 0, -6.5f, 2, 11, 3, 11);
            s.Box(Hair, -5, 6, 6, 7, 4, 6, Quaternion.Euler(0, 0, 22));
            s.Box(Chestnut, 3.5f, 7, 6, 10, 4, 6, Quaternion.Euler(0, 0, -13));
            for (int side = -1; side <= 1; side += 2)
            {
                s.Box(Hair, side * 8, 2, 3, 3, 10, 7);
                s.Box(Skin, side * 8, -2, 3, 2, 4, 3);
                s.Box(Gold, side * 8, -4, 4, 2, 2.5f, 2);
                s.Box(Chestnut, side * 3.7f, 2.5f, 8, 3.5f, .8f, 1, Quaternion.Euler(0, 0, -side * 9));
                s.Box(Hair, side * 3.7f, 0, 8, 2.7f, 2.4f, 1);
                s.Box(Hair, side * 5, .7f, 8, 1.8f, .9f, .9f);
                s.Box(Pearl, side * 3.3f, .5f, 8.6f, 1, 1, .6f);
                s.Box(0xe57358, side * 5, -2.3f, 8, 3, 1.3f, .7f);
                s.Box(Rouge, side * 1.9f, -3.7f, 8, 1.3f, 1.1f, 1);
            }
            s.Box(Rouge, 0, -4.5f, 8, 3, 1.2f, 1);
            s.Box(Leaf, -8, 7, 7, 3, 9, 2, Quaternion.Euler(0, 0, 28));
            Blossom(s, -8, 5, 9, 4.6f, Coral);
        }
    }
}
