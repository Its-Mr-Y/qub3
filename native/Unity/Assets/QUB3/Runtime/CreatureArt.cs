using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Original fishvox.js mesh triangles/palette, converted OFFLINE. Never evaluate JavaScript in the player.
    // Asset coordinates are source right-handed (+z towards head); Unity reflects z AND triangle winding.
    public static class CreatureArt
    {
        public const int MaxTemplates = 12;

        sealed class Template
        {
            public Mesh[] Meshes;
            public Material[] Materials;
            public Material[] HaloMaterials;
        }

        static readonly Dictionary<string, Template> cache = new Dictionary<string, Template>();
        static JObject catalog;
        static readonly CreatureArtLifetime lifetime = new CreatureArtLifetime(MaxTemplates);
        static Material silhouetteMaterial;
        static Mesh haloQuad;
        static Texture2D haloTexture;
        public static int CachedCount => cache.Count;
        public static int ActiveCount => lifetime.ActiveCount;
        public static JObject Catalog =>
            catalog ?? (catalog = JObject.Parse(Require("OriginalCreatures/catalog").text));
        public static JArray Order => (JArray)Catalog["order"];

        static TextAsset Require(string name)
        {
            var a = Resources.Load<TextAsset>(name);
            if (!a)
                throw new InvalidDataException("Missing original creature resource " + name);
            return a;
        }

        static Shader Shader(string path)
        {
            var s = Resources.Load<Shader>("Shaders/" + path);
            if (!s)
                throw new InvalidDataException("Missing creature shader " + path);
            return s;
        }

        static Color SourceColor(string hex)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out var c))
                throw new InvalidDataException("Invalid source palette " + hex);
            return c;
        }

        static void Release(UnityEngine.Object obj)
        {
            if (!obj)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(obj);
            else
                UnityEngine.Object.DestroyImmediate(obj);
        }

        static void Evict(string victim)
        {
            lifetime.Forget(victim); // Refuse to dispose a mesh/material while an instance still references it.
            var e = cache[victim];
            cache.Remove(victim);
            foreach (var m in e.Meshes)
                Release(m);
            foreach (var m in e.Materials)
                Release(m);
            foreach (var m in e.HaloMaterials)
                if (m)
                    Release(m);
        }

        public static void ClearInactive()
        {
            var keys = new List<string>(cache.Keys);
            foreach (var k in keys)
                if (lifetime.Inactive(k))
                    Evict(k);
            if (cache.Count == 0)
            {
                Release(haloQuad);
                Release(haloTexture);
                Release(silhouetteMaterial);
                haloQuad = null;
                haloTexture = null;
                silhouetteMaterial = null;
            }
        }

        static Template Load(string id, JObject definition)
        {
            using (
                var r = new BinaryReader(
                    new MemoryStream(Require("OriginalCreatures/" + id).bytes, false)
                )
            )
            {
                if (new string(r.ReadChars(4)) != "QCR1")
                    throw new InvalidDataException("Unknown creature geometry format");
                int count = r.ReadInt32();
                if (count < 1 || count > 10)
                    throw new InvalidDataException("Invalid creature shade count");
                var e = new Template
                {
                    Meshes = new Mesh[count],
                    Materials = new Material[count],
                    HaloMaterials = new Material[count],
                };
                var palette = (JObject)definition["palette"];
                try
                {
                    for (int shadeIndex = 0; shadeIndex < count; shadeIndex++)
                    {
                        string shade = ((char)r.ReadByte()).ToString();
                        int vertices = r.ReadInt32();
                        if (vertices <= 0 || vertices > 200000 || vertices % 3 != 0)
                            throw new InvalidDataException("Invalid creature vertex count");
                        var pos = new Vector3[vertices];
                        var norms = new Vector3[vertices];
                        var tris = new int[vertices];
                        for (int i = 0; i < vertices; i++)
                            pos[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), -r.ReadSingle());
                        for (int i = 0; i < vertices; i++)
                            norms[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), -r.ReadSingle());
                        for (int i = 0; i < vertices; i += 3)
                        {
                            tris[i] = i;
                            tris[i + 1] = i + 2;
                            tris[i + 2] = i + 1;
                        }
                        var mesh = new Mesh
                        {
                            name = "fishvox " + id + " " + shade,
                            indexFormat =
                                vertices > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                        };
                        mesh.vertices = pos;
                        mesh.normals = norms;
                        mesh.triangles = tris;
                        mesh.RecalculateBounds();
                        e.Meshes[shadeIndex] = mesh;
                        if (palette[shade] == null)
                            throw new InvalidDataException("Missing shade palette " + shade);
                        bool glow = shade == "g" || shade == "w" || shade == "x";
                        var mat = new Material(
                            Shader(
                                shade == "t" ? "CreatureTransparent"
                                : glow ? "CreatureGlow"
                                : "CreatureLit"
                            )
                        )
                        {
                            name = "fishvox " + id + " " + shade,
                            color = SourceColor((string)palette[shade]),
                        };
                        if (shade == "t")
                        {
                            var c = mat.color;
                            c.a = .38f;
                            mat.color = c;
                        }
                        e.Materials[shadeIndex] = mat;
                        if (glow)
                        {
                            EnsureHalo();
                            var halo = new Material(Shader("CreatureHalo"))
                            {
                                mainTexture = haloTexture,
                            };
                            var c = mat.color;
                            c.a = .35f;
                            halo.color = c;
                            e.HaloMaterials[shadeIndex] = halo;
                        }
                    }
                    if (r.BaseStream.Position != r.BaseStream.Length)
                        throw new InvalidDataException("Trailing creature data");
                    return e;
                }
                catch
                {
                    foreach (var m in e.Meshes)
                        Release(m);
                    foreach (var m in e.Materials)
                        Release(m);
                    foreach (var m in e.HaloMaterials)
                        Release(m);
                    throw;
                }
            }
        }

        static void EnsureHalo()
        {
            if (haloQuad)
                return;
            // Original canvas gradient white: .6 alpha at centre, zero at radius 16; additive sprites.
            var pixels = new Color32[32 * 32];
            for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float r = Mathf.Clamp01(
                    1f - Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f)) / 16f
                );
                pixels[y * 32 + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(r * 153));
            }
            haloTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false)
            {
                name = "Original creature halo",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            haloTexture.SetPixels32(pixels);
            haloTexture.Apply(false, true);
            haloQuad = new Mesh { name = "Creature sprite plane" };
            haloQuad.vertices = new[]
            {
                new Vector3(-.5f, -.5f),
                new Vector3(.5f, -.5f),
                new Vector3(.5f, .5f),
                new Vector3(-.5f, .5f),
            };
            haloQuad.uv = new[]
            {
                new Vector2(0, 0),
                new Vector2(1, 0),
                new Vector2(1, 1),
                new Vector2(0, 1),
            };
            haloQuad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        }

        public static GameObject Spawn(string id, Transform parent, bool silhouette = false)
        {
            var definition = Catalog["models"]?[id] as JObject;
            if (definition == null)
                throw new ArgumentException("Unknown original creature or junk: " + id);
            if (!cache.TryGetValue(id, out var entry))
            {
                // Decode before eviction so a damaged asset cannot evict an existing valid template.
                string victim = lifetime.Victim(id);
                entry = Load(id, definition);
                if (victim != null)
                    Evict(victim);
                lifetime.Register(id);
                cache.Add(id, entry);
            }
            lifetime.Retain(id);
            if (silhouette && !silhouetteMaterial)
                silhouetteMaterial = new Material(Shader("CreatureGlow"))
                {
                    color = SourceColor("#292932"),
                };
            GameObject root = null;
            try
            {
                root = new GameObject("Original creature " + id);
                root.SetActive(false);
                root.transform.SetParent(parent, false);
                var owner = root.AddComponent<CreatureArtInstance>();
                owner.Initialize(id);
                for (int i = 0; i < entry.Meshes.Length; i++)
                {
                    var child = new GameObject("Shade " + i);
                    child.transform.SetParent(root.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = entry.Meshes[i];
                    child.AddComponent<MeshRenderer>().sharedMaterial = silhouette
                        ? silhouetteMaterial
                        : entry.Materials[i];
                }
                if (!silhouette)
                {
                    foreach (var v in (JArray)definition["halo"])
                    {
                        string shade = (string)v[3];
                        Material halo = null;
                        for (int i = 0; i < entry.Materials.Length; i++)
                            if (
                                entry
                                    .Materials[i]
                                    .name.EndsWith(" " + shade, StringComparison.Ordinal)
                            )
                            {
                                halo = entry.HaloMaterials[i];
                                break;
                            }
                        if (!halo)
                            throw new InvalidDataException("Unmapped glow shade " + shade);
                        var sprite = new GameObject("Glow sprite");
                        sprite.transform.SetParent(root.transform, false);
                        sprite.transform.localPosition = new Vector3(
                            (float)v[0],
                            (float)v[1],
                            -(float)v[2]
                        );
                        sprite.transform.localScale = Vector3.one * 3;
                        sprite.AddComponent<MeshFilter>().sharedMesh = haloQuad;
                        sprite.AddComponent<MeshRenderer>().sharedMaterial = halo;
                        sprite.AddComponent<CreatureArtBillboard>();
                    }
                }
                root.SetActive(true);
                return root;
            }
            catch
            {
                if (root)
                {
                    root.GetComponent<CreatureArtInstance>().Detach();
                    Release(root);
                }
                lifetime.Release(id);
                throw;
            }
        }

        internal static void InstanceGone(string id)
        {
            lifetime.Release(id);
        }

        // Use the source's intended onscreen size/span, without modifying its exported dimensions.
        public static float DisplayScale(string id)
        {
            var d = (JObject)Catalog["models"][id];
            var min = (JArray)d["min"];
            var max = (JArray)d["max"];
            float span = 0;
            for (int i = 0; i < 3; i++)
                span = Mathf.Max(span, (float)max[i] - (float)min[i]);
            string size = (string)d["size"];
            return (
                    size == "tiny" ? 2
                    : size == "small" ? 3
                    : size == "medium" ? 4.5f
                    : size == "large" ? 6
                    : 8
                ) / span;
        }
    }

    public sealed class CreatureArtInstance : MonoBehaviour
    {
        string id;

        internal void Initialize(string species) => id = species;

        internal void Detach() => id = null;

        void OnDestroy()
        {
            if (id != null)
                CreatureArt.InstanceGone(id);
        }
    }

    public sealed class CreatureArtBillboard : MonoBehaviour
    {
        void LateUpdate()
        {
            if (Camera.main)
                transform.rotation = Camera.main.transform.rotation;
        }
    }
}
