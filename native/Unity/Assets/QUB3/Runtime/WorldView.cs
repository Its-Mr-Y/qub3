using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    public sealed class WorldView : MonoBehaviour
    {
        GameObject worldRoot,
            shipsRoot;
        Camera camera3d;
        readonly Dictionary<int, Transform> ships = new Dictionary<int, Transform>();
        readonly List<Material> materials = new List<Material>();
        readonly List<Mesh> meshes = new List<Mesh>();
        Material metal,
            gold,
            light,
            shipMaterial,
            glass;

        public static Vector3 Position(V3 p) => new Vector3((float)p.X, (float)p.Y, (float)-p.Z);

        public static Quaternion Rotation(Q4 q) =>
            new Quaternion((float)-q.X, (float)-q.Y, (float)q.Z, (float)q.W);

        void Awake()
        {
            metal = Material(new Color(.17f, .23f, .3f));
            gold = Material(new Color(.65f, .4f, .09f));
            light = Material(new Color(.2f, .8f, 1), true);
            shipMaterial = Material(new Color(.42f, .65f, .78f));
            glass = Material(new Color(.05f, .2f, .35f), true);
            var cam = new GameObject("Native flight camera");
            camera3d = cam.AddComponent<Camera>();
            camera3d.nearClipPlane = .5f;
            camera3d.farClipPlane = 15000;
            camera3d.fieldOfView = 72;
            camera3d.clearFlags = CameraClearFlags.SolidColor;
            camera3d.backgroundColor = new Color(.008f, .012f, .035f);
            cam.AddComponent<AudioListener>();
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.8f;
            sun.transform.rotation = Quaternion.Euler(35, 20, 0);
            RenderSettings.ambientLight = new Color(.3f, .35f, .45f);
        }

        Material Material(Color color, bool emissive = false)
        {
            var m = new Material(Shader.Find("Standard"));
            m.color = color;
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * 1.5f);
            }
            materials.Add(m);
            return m;
        }

        public void Clear()
        {
            if (worldRoot)
                Destroy(worldRoot);
            if (shipsRoot)
                Destroy(shipsRoot);
            foreach (var mesh in meshes)
                Destroy(mesh);
            meshes.Clear();
            ships.Clear();
        }

        GameObject Root(string name, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g;
        }

        GameObject Box(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = scale;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(g.GetComponent<Collider>());
            return g;
        }

        public void Build(World world)
        {
            Clear();
            worldRoot = new GameObject("Authoritative Hub geometry");
            shipsRoot = new GameObject("Snapshot ships");
            foreach (var body in world.Bodies)
            {
                if (body.Kind == "box")
                {
                    Box(
                        "Station support",
                        worldRoot.transform,
                        Position(body.Position),
                        new Vector3(
                            (float)body.Half.X * 2,
                            (float)body.Half.Y * 2,
                            (float)body.Half.Z * 2
                        ),
                        gold
                    );
                }
                else if (body.Kind == "core")
                    Revolve(
                        "Hub spindle",
                        new[]
                        {
                            new Vector2(0, -500),
                            new Vector2(18, -500),
                            new Vector2(230, 250),
                            new Vector2(18, 1000),
                            new Vector2(0, 1000),
                        },
                        Vector3.zero,
                        metal
                    );
                else if (body.Kind == "ring")
                    Revolve(
                        "Parking ring",
                        new[]
                        {
                            new Vector2(460, -24),
                            new Vector2(620, -24),
                            new Vector2(620, 0),
                            new Vector2(460, 0),
                            new Vector2(460, -24),
                        },
                        Vector3.zero,
                        gold
                    );
                else if (body.Kind == "halo")
                    Torus("Station halo", 330, 6, new Vector3(0, 550, 0), light);
                else if (body.Kind == "voxels")
                    VoxelMesh(body, (float)world.VoxelSize);
                else
                    Box(
                        "World body approximation",
                        worldRoot.transform,
                        Position(body.Position),
                        Vector3.one * (float)(body.Radius * 2),
                        metal
                    );
            }
            Torus(
                "Central ring",
                (float)world.TorusRadius,
                (float)world.TorusTube,
                Vector3.zero,
                metal
            );
            foreach (Newtonsoft.Json.Linq.JObject gate in world.Gates)
            {
                Vector3 p = Position(FlightState.Vector(gate["p"]));
                var g = Box(
                    "Gate to " + (string)gate["to"],
                    worldRoot.transform,
                    p,
                    new Vector3(40, 40, 6),
                    light
                );
                var text = new GameObject("Gate label").AddComponent<TextMesh>();
                text.text = (string)gate["to"];
                text.characterSize = 7;
                text.anchor = TextAnchor.MiddleCenter;
                text.transform.SetParent(g.transform, false);
                text.transform.localScale = new Vector3(.025f, .025f, .16f);
                text.transform.localPosition = new Vector3(0, 1, 0);
            }
            // A single batched star mesh, not thousands of GameObjects.
            var starVerts = new List<Vector3>();
            var starTris = new List<int>();
            var random = new System.Random(131071);
            for (int i = 0; i < 400; i++)
            {
                var p =
                    new Vector3(
                        (float)(random.NextDouble() * 2 - 1),
                        (float)(random.NextDouble() * 2 - 1),
                        (float)(random.NextDouble() * 2 - 1)
                    ).normalized * 6500;
                int n = starVerts.Count;
                starVerts.Add(p + Vector3.up * 3);
                starVerts.Add(p + Vector3.right * 3);
                starVerts.Add(p - Vector3.up * 3);
                starVerts.Add(p - Vector3.right * 3);
                starTris.AddRange(
                    new[] { n, n + 1, n + 2, n, n + 2, n + 3, n + 2, n + 1, n, n + 3, n + 2, n }
                );
            }
            AddMesh("Stars", starVerts, starTris, Vector3.zero, light);
        }

        void AddMesh(
            string name,
            List<Vector3> vertices,
            List<int> triangles,
            Vector3 position,
            Material mat
        )
        {
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            var obj = Root(name, worldRoot.transform);
            obj.transform.position = position;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }

        void Revolve(string name, Vector2[] profile, Vector3 position, Material mat)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            const int segments = 96;
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2 / segments;
                foreach (var p in profile)
                    v.Add(new Vector3(p.x * Mathf.Cos(angle), p.y, p.x * Mathf.Sin(angle)));
            }
            int count = profile.Length;
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < count - 1; j++)
            {
                int a = i * count + j,
                    b = a + count;
                tri.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1, a + 1, b, a, b + 1, b, a + 1 });
            }
            AddMesh(name, v, tri, position, mat);
        }

        void Torus(string name, float radius, float tube, Vector3 center, Material mat)
        {
            var p = new Vector2[17];
            for (int i = 0; i < p.Length; i++)
            {
                float a = i * Mathf.PI * 2 / (p.Length - 1);
                p[i] = new Vector2(radius + Mathf.Cos(a) * tube, Mathf.Sin(a) * tube);
            }
            Revolve(name, p, center, mat);
        }

        void VoxelMesh(Body body, float size)
        {
            var v = new List<Vector3>();
            var tri = new List<int>();
            var directions = new[]
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(-1, 0, 0),
                new Vector3Int(0, 1, 0),
                new Vector3Int(0, -1, 0),
                new Vector3Int(0, 0, 1),
                new Vector3Int(0, 0, -1),
            };
            foreach (var cell in body.Solid)
            {
                int x = cell.Item1,
                    y = cell.Item2,
                    z = cell.Item3;
                foreach (var d in directions)
                {
                    if (body.Solid.Contains((x + d.x, y + d.y, z + d.z)))
                        continue;
                    Vector3 normal = new Vector3(d.x, d.y, d.z),
                        a = Mathf.Abs(d.y) > .5f ? Vector3.right : Vector3.up,
                        b = Vector3.Cross(normal, a);
                    Vector3 center = new Vector3(x, y, z) + normal * .5f;
                    int n = v.Count;
                    foreach (
                        var point in new[]
                        {
                            center - a * .5f - b * .5f,
                            center + a * .5f - b * .5f,
                            center + a * .5f + b * .5f,
                            center - a * .5f + b * .5f,
                        }
                    )
                        v.Add(new Vector3(point.x, point.y, -point.z) * size);
                    tri.AddRange(new[] { n, n + 2, n + 1, n, n + 3, n + 2 });
                }
            }
            AddMesh("Derelict " + body.Id, v, tri, Position(body.Position), metal);
        }

        Transform MakeShip(int id, string name)
        {
            var root = Root(name, shipsRoot.transform);
            Box("Hull", root.transform, Vector3.zero, new Vector3(3, 2, 7), shipMaterial);
            Box(
                "Wings",
                root.transform,
                new Vector3(0, -.3f, -.7f),
                new Vector3(10, .6f, 3),
                shipMaterial
            );
            Box(
                "Canopy",
                root.transform,
                new Vector3(0, 1, 1),
                new Vector3(1.6f, 1.3f, 2.5f),
                glass
            );
            Box(
                "Native engine",
                root.transform,
                new Vector3(0, 0, -3.6f),
                new Vector3(2, 1, .3f),
                light
            );
            ships[id] = root.transform;
            return root.transform;
        }

        public void Draw(Game game, Vector3 local, double now)
        {
            if (!shipsRoot)
                return;
            foreach (var pair in game.Ships)
            {
                var info = pair.Value;
                if (!ships.TryGetValue(pair.Key, out Transform t))
                    t = MakeShip(pair.Key, info.Name);
                var pose = info.Pose(now);
                if (pair.Key == game.You)
                {
                    t.gameObject.SetActive(true);
                    t.position = local;
                    t.rotation = Rotation(game.Predictor.State.Rotation);
                }
                else if (pose != null)
                {
                    t.gameObject.SetActive(pose.Alive);
                    t.position = Position(pose.P);
                    t.rotation = Rotation(pose.Q);
                }
            }
            var gone = new List<int>();
            foreach (var p in ships)
                if (!game.Ships.ContainsKey(p.Key))
                {
                    Destroy(p.Value.gameObject);
                    gone.Add(p.Key);
                }
            foreach (int id in gone)
                ships.Remove(id);
            Quaternion rotation = Rotation(game.Predictor.State.Rotation);
            Vector3 desired = local + rotation * new Vector3(0, 9, -27);
            camera3d.transform.position = desired;
            camera3d.transform.rotation = Quaternion.LookRotation(
                local + rotation * Vector3.forward * 25 - desired,
                rotation * Vector3.up
            );
            // Whale art parity is deferred; do not invent its authoritative shape from a guessed packet.
        }

        void OnDestroy()
        {
            Clear();
            foreach (var mat in materials)
                Destroy(mat);
            if (camera3d)
                Destroy(camera3d.gameObject);
        }
    }
}
