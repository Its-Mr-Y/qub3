using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Source-derived, receive-only Hub whale. OriginalArt owns cached source meshes;
    // this view owns only its two VFX meshes and per-whale material instances.
    public sealed class WhaleView : IDisposable
    {
        readonly List<Material> ownedMaterials = new List<Material>(20);
        readonly List<Surface> surfaces = new List<Surface>(12);
        readonly List<Material> mistMaterials = new List<Material>(3);
        GameObject root;
        Transform body, jaw, tail, leftFin, rightFin, cloud, portal, disc;
        Material eyeLight, portalLip;
        Mesh quad, ring;
        JObject lastPacket;
        double received;
        float jawAngle;
        bool disposed;
        public long Id { get; private set; }
        public bool Visible => root && root.activeSelf;
        public int Puffs => cloud ? cloud.childCount : 0;

        sealed class Surface
        {
            public Material Material;
            public Color BaseColor;
            public bool Eye;
        }

        static Vector3 Local(JToken token)
        {
            if (!(token is JArray a) || a.Count != 3)
                throw new InvalidDataException("Malformed source whale pivot/VFX position");
            float[] values = new float[3];
            for (int i = 0; i < 3; i++)
            {
                if (a[i].Type != JTokenType.Float && a[i].Type != JTokenType.Integer)
                    throw new InvalidDataException("Nonnumeric source whale position");
                double d = (double)a[i];
                if (double.IsNaN(d) || double.IsInfinity(d) || Math.Abs(d) > 10000)
                    throw new InvalidDataException("Unbounded source whale position");
                values[i] = (float)d;
            }
            return new Vector3(values[0], values[1], -values[2]);
        }

        static float Size(JToken token)
        {
            if (token == null || (token.Type != JTokenType.Float && token.Type != JTokenType.Integer))
                throw new InvalidDataException("Missing original whale sprite size");
            double d = (double)token;
            if (double.IsNaN(d) || double.IsInfinity(d) || d <= 0 || d > 10000)
                throw new InvalidDataException("Invalid original whale sprite size");
            return (float)d;
        }

        static Shader SourceShader(string name)
        {
            var shader = Resources.Load<Shader>("Shaders/" + name);
            if (!shader) throw new InvalidDataException("Missing native whale shader " + name);
            return shader;
        }

        Material Own(Material material)
        {
            ownedMaterials.Add(material);
            return material;
        }

        static Mesh Quad()
        {
            var mesh = new Mesh { name = "Owned source whale VFX billboard" };
            mesh.vertices = new[] {new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),
                new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
            mesh.uv = new[] {new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            mesh.triangles = new[] {0,1,2,0,2,3};
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.414214f);
            return mesh;
        }

        static Mesh Torus()
        {
            // Original Three TorusGeometry(.375,.009,8,64): 8 radial, 64 tubular.
            const int radial = 8, tubular = 64;
            var mesh = new Mesh { name = "Owned source whale portal lip" };
            var vertices = new Vector3[(radial + 1) * (tubular + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[radial * tubular * 6];
            for (int j = 0; j <= radial; j++)
            for (int i = 0; i <= tubular; i++)
            {
                double u = i * Math.PI * 2 / tubular, v = j * Math.PI * 2 / radial;
                double r = .375 + .009 * Math.Cos(v);
                int k = j * (tubular + 1) + i;
                vertices[k] = new Vector3((float)(r * Math.Cos(u)), (float)(r * Math.Sin(u)),
                    (float)(-.009 * Math.Sin(v))); // Reflect original +Z once.
                uv[k] = new Vector2((float)i / tubular, (float)j / radial);
            }
            int at = 0;
            for (int j = 1; j <= radial; j++)
            for (int i = 1; i <= tubular; i++)
            {
                int a = (tubular + 1) * j + i - 1, b = (tubular + 1) * (j - 1) + i - 1,
                    c = (tubular + 1) * (j - 1) + i, d = (tubular + 1) * j + i;
                triangles[at++] = a; triangles[at++] = d; triangles[at++] = b;
                triangles[at++] = b; triangles[at++] = d; triangles[at++] = c;
            }
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        Transform Part(Transform parent, JObject parts, string name)
        {
            if (!(parts[name] is JObject entry)) throw new InvalidDataException("Missing source whale joint " + name);
            var joint = new GameObject("whale-" + name + "-pivot").transform;
            joint.SetParent(parent, false);
            joint.localPosition = Local(entry["pivot"]);
            var section = OriginalArt.Spawn("whale-" + name, joint);
            section.transform.localPosition = Vector3.zero; // Mesh is exported pivot-local.
            return joint;
        }

        void Sprite(Transform parent, Vector3 position, float diameter, Mesh mesh, Material material, string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = Vector3.one * diameter;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        public WhaleView(Transform parent, long id)
        {
            if (!parent) throw new ArgumentNullException(nameof(parent));
            Id = id;
            try
            {
                var catalog = Resources.Load<TextAsset>("OriginalArt/manifest");
                if (!catalog) throw new InvalidDataException("Missing source art manifest");
                var art = JObject.Parse(catalog.text)["whale"] as JObject;
                var parts = art?["parts"] as JObject;
                var puffs = art?["puffs"] as JArray;
                var glints = art?["glints"] as JArray;
                if (parts == null || puffs == null || puffs.Count != 17
                    || glints == null || glints.Count != 2)
                    throw new InvalidDataException("Missing exact source whale articulation/VFX catalog");
                Shader surfaceShader = SourceShader("WhaleSurface"),
                    eyeShader = SourceShader("WhaleEye"),
                    portalShader = SourceShader("WhalePortal"),
                    mistShader = SourceShader("SectorCloud");
                var glow = Resources.Load<Texture2D>("Whale/glow");
                var spiral = Resources.Load<Texture2D>("Whale/portal");
                if (!glow || !spiral || glow.width != 64 || spiral.width != 512)
                    throw new InvalidDataException("Missing source Canvas whale textures");
                root = new GameObject("whale"); // Existing Hub world lifecycle recognizes this owned root.
                root.SetActive(false);
                root.transform.SetParent(parent, false);
                body = OriginalArt.Spawn("whale-trunk", root.transform).transform;
                body.name = "whale-body";
                jaw = Part(body, parts, "jaw");
                tail = Part(body, parts, "tail");
                leftFin = Part(body, parts, "leftFin");
                rightFin = Part(body, parts, "rightFin");
                var eyeCalm = OriginalArt.ColorOf("#88fff0");
                foreach (var renderer in body.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var original = renderer.sharedMaterial;
                    if (!original) throw new InvalidDataException("Whale surface without source material");
                    var owned = Own(new Material(original) { name = "Owned whale " + original.name });
                    bool basic = original.shader.name == "QUB3/OriginalVertexGlow";
                    owned.shader = surfaceShader;
                    owned.SetFloat("_Basic", basic ? 1 : 0);
                    var baseColor = original.color;
                    renderer.sharedMaterial = owned;
                    renderer.shadowCastingMode = ShadowCastingMode.Off; // Original Three Mesh defaults false.
                    surfaces.Add(new Surface { Material = owned, BaseColor = baseColor,
                        Eye = Math.Abs(baseColor.r - eyeCalm.r) < .001f
                            && Math.Abs(baseColor.g - eyeCalm.g) < .001f
                            && Math.Abs(baseColor.b - eyeCalm.b) < .001f });
                }
                quad = Quad();
                ring = Torus();
                eyeLight = Own(new Material(eyeShader) { name = "Owned source whale eye glints" });
                eyeLight.SetTexture("_MainTex", glow);
                foreach (JObject entry in glints)
                    Sprite(body, Local(entry["p"]), Size(entry["size"]), quad, eyeLight,
                        "whale-eye-glint");
                cloud = new GameObject("whale-cloud").transform;
                cloud.SetParent(root.transform, false);
                for (int i = 0; i < 3; i++)
                {
                    var material = Own(new Material(mistShader) { name = "Owned source whale mist " + i });
                    material.SetTexture("_MainTex", glow);
                    material.color = OriginalArt.ColorOf((string)puffs[i]["color"]);
                    mistMaterials.Add(material);
                }
                for (int i = 0; i < puffs.Count; i++)
                {
                    var entry = (JObject)puffs[i];
                    Sprite(cloud, Local(entry["p"]), Size(entry["size"]), quad,
                        mistMaterials[i % 3], "whale-mist-" + i);
                }
                portal = new GameObject("whale-wormhole").transform;
                portal.SetParent(root.transform, false);
                disc = new GameObject("whale-portal-disc").transform;
                disc.SetParent(portal, false);
                disc.gameObject.AddComponent<MeshFilter>().sharedMesh = quad;
                var discMaterial = Own(new Material(portalShader) { name = "Owned source whale spiral" });
                discMaterial.SetTexture("_MainTex", spiral);
                disc.gameObject.AddComponent<MeshRenderer>().sharedMaterial = discMaterial;
                var lip = new GameObject("whale-portal-lip");
                lip.transform.SetParent(portal, false);
                lip.AddComponent<MeshFilter>().sharedMesh = ring;
                portalLip = Own(new Material(portalShader) { name = "Owned source whale lip" });
                portalLip.color = OriginalArt.ColorOf("#9cfff0");
                lip.AddComponent<MeshRenderer>().sharedMaterial = portalLip;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static Vector3 SourceVector(double[] p) => new Vector3((float)p[0], (float)p[1], (float)-p[2]);

        public void Draw(WhalePresentation state, JObject packet, WorldView view, double now, double dt)
        {
            if (disposed || !root || state == null || state.Id != Id)
                throw new InvalidOperationException("Whale view identity is no longer admitted");
            if (!ReferenceEquals(lastPacket, packet)) { lastPacket = packet; received = now; }
            var frame = state.Evaluate(now, received, Math.Max(0, dt), jawAngle);
            Vector3 direction = SourceVector(state.Direction);
            // Three Object3D.lookAt points local +Z at `dir`. Reflected exported geometry
            // points source +Z along native -Z, hence native +Z must face -dir.
            Quaternion aim = Quaternion.LookRotation(-direction, Vector3.up);
            Vector3 target = view.Relative(new V3(state.Position[0], state.Position[1], state.Position[2]));
            if (!root.activeSelf)
            {
                body.position = target;
                body.rotation = aim;
                root.SetActive(true);
            }
            else
            {
                body.position = Vector3.LerpUnclamped(body.position, target, (float)frame.BodyBlend);
                body.rotation = Quaternion.SlerpUnclamped(body.rotation, aim, (float)frame.BodyBlend);
            }
            tail.localRotation = Quaternion.Euler((float)(-frame.TailX * Mathf.Rad2Deg), 0, 0);
            leftFin.localRotation = Quaternion.Euler(0, 0, (float)(frame.FinZ * Mathf.Rad2Deg));
            rightFin.localRotation = Quaternion.Euler(0, 0, (float)(-frame.FinZ * Mathf.Rad2Deg));
            jawAngle = (float)frame.JawX;
            jaw.localRotation = Quaternion.Euler(-jawAngle * Mathf.Rad2Deg, 0, 0);
            foreach (var surface in surfaces)
            {
                var color = surface.Eye
                    ? OriginalArt.ColorOf(frame.Angry ? "#ff2b27" : "#88fff0")
                    : surface.BaseColor;
                color.a = (float)frame.Fade;
                surface.Material.color = color;
                surface.Material.SetFloat("_ClipEnabled", frame.Clipping ? 1 : 0);
            }
            var eye = OriginalArt.ColorOf(frame.Angry ? "#ff190d" : "#66ffe2");
            eye.a = (float)frame.EyeOpacity;
            eyeLight.color = eye;
            eyeLight.SetFloat("_ClipEnabled", frame.Clipping ? 1 : 0);
            cloud.gameObject.SetActive(frame.CloudVisible);
            if (frame.CloudVisible)
            {
                var cp = state.Cloud;
                cloud.position = view.Relative(new V3(cp[0], cp[1], cp[2]));
            }
            for (int i = 0; i < mistMaterials.Count; i++)
            {
                Color c = mistMaterials[i].color;
                c.a = (float)frame.MistOpacity;
                mistMaterials[i].color = c;
            }
            portal.gameObject.SetActive(frame.PortalVisible);
            if (frame.PortalVisible)
            {
                var pp = state.Portal;
                portal.position = view.Relative(new V3(pp[0], pp[1], pp[2]));
                portal.rotation = aim;
                portal.localScale = Vector3.one * (float)frame.PortalScale;
                disc.localRotation = Quaternion.Euler(0, 0, (float)(frame.DiscRotation * 180 / Math.PI % 360));
                Color color = portalLip.color; color.a = (float)frame.LipOpacity;
                portalLip.color = color;
                if (frame.Clipping)
                {
                    // Source v.plane uses -axis at portal; this is per-whale material,
                    // never Renderer.localClippingEnabled or any shared environment state.
                    Vector3 normal = direction.normalized;
                    Vector3 point = portal.position;
                    foreach (var surface in surfaces)
                    {
                        surface.Material.SetVector("_ClipNormal", normal);
                        surface.Material.SetVector("_ClipPoint", point);
                    }
                    eyeLight.SetVector("_ClipNormal", normal);
                    eyeLight.SetVector("_ClipPoint", point);
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root) root.SetActive(false);
            foreach (var material in ownedMaterials) OwnedUnityResources.Release(material);
            ownedMaterials.Clear();
            OwnedUnityResources.Release(quad);
            OwnedUnityResources.Release(ring);
            OwnedUnityResources.Release(root);
            root = null;
            lastPacket = null;
        }
    }
}
