using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Camera-space original meshes, not a replacement ship shell. Exported offline from _cockpit.js.
    public sealed class CockpitView : MonoBehaviour
    {
        Transform deck;
        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<Material> materials = new List<Material>();
        readonly List<MeshRenderer> orderedRenderers = new List<MeshRenderer>();
        readonly List<Mesh> orderedMeshes = new List<Mesh>();
        readonly List<bool> preCompositeEnabled = new List<bool>();
        bool withheldForComposite;
        readonly Dictionary<string, Material> screens = new Dictionary<string, Material>();
        readonly Dictionary<string, Material> lamps = new Dictionary<string, Material>();
        bool initialized;
        public int MeshCount => meshes.Count;
        public Transform Deck => deck;
        public IReadOnlyDictionary<string, Material> ScreenMaterials => screens;

        public void Initialize()
        {
            if (initialized)
                return;
            initialized = true;
            var asset = Resources.Load<TextAsset>("OriginalCockpit/cockpit");
            if (!asset)
                throw new InvalidOperationException("Missing original cockpit export");
            var model = JObject.Parse(asset.text);
            if ((string)model["format"] != "QUB3-COCKPIT-1")
                throw new InvalidOperationException("Unknown cockpit format");
            deck = new GameObject("Original closed canopy and projectors").transform;
            deck.SetParent(transform, false);
            var objects = (JArray)model["meshes"];
            var orders = objects
                .Select(o => (double)o["order"])
                .Distinct()
                .OrderBy(n => n)
                .ToList();
            foreach (var item in objects)
            {
                var data = (JObject)item;
                var p = (JArray)data["positions"];
                var n = (JArray)data["normals"];
                var uv = (JArray)data["uv"];
                var vertices = new Vector3[p.Count / 3];
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = new Vector3(
                        (float)p[i * 3],
                        (float)p[i * 3 + 1],
                        -(float)p[i * 3 + 2]
                    );
                var mesh = new Mesh { name = "Original cockpit " + meshes.Count };
                meshes.Add(mesh);
                mesh.vertices = vertices;
                if (n.Count == p.Count)
                {
                    var normals = new Vector3[vertices.Length];
                    for (int i = 0; i < normals.Length; i++)
                        normals[i] = new Vector3(
                            (float)n[i * 3],
                            (float)n[i * 3 + 1],
                            -(float)n[i * 3 + 2]
                        );
                    mesh.normals = normals;
                }
                var triangles = ((JArray)data["indices"]).Select(v => (int)v).ToArray();
                // Reflection from Three right-handed -Z to Unity +Z reverses winding.
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int t = triangles[i + 1];
                    triangles[i + 1] = triangles[i + 2];
                    triangles[i + 2] = t;
                }
                mesh.triangles = triangles;
                if (uv.Count > 0)
                {
                    var coords = new Vector2[uv.Count / 2];
                    for (int i = 0; i < coords.Length; i++)
                        coords[i] = new Vector2((float)uv[i * 2], (float)uv[i * 2 + 1]);
                    mesh.uv = coords;
                }
                mesh.RecalculateBounds();
                var m = data["material"];
                var c = m["color"];
                var material = new Material(Shader.Find("QUB3/OriginalCockpit"));
                materials.Add(material);
                material.SetColor(
                    "_Color",
                    new Color((float)c[0], (float)c[1], (float)c[2], (float)c[3])
                );
                material.SetFloat("_Standard", (bool)m["basic"] ? 0 : 1);
                material.SetFloat("_Metalness", (float)m["metalness"]);
                material.SetFloat("_Roughness", (float)m["roughness"]);
                material.SetInt(
                    "_Cull",
                    (int)((bool)m["doubleSided"] ? CullMode.Off : CullMode.Back)
                );
                // Each distinct source order gets a distinct queue; no lost .001 insertion ordering.
                material.renderQueue = 3000 + orders.IndexOf((double)data["order"]);
                string id = (string)data["id"];
                if (id == "engine" || id == "gear")
                    lamps.Add(id, material);
                else if (id.Length > 0)
                {
                    screens.Add(id, material);
                    material.SetFloat("_UseTexture", 1);
                    // Blank until real readouts are bound; never opaque white placeholders.
                    material.mainTexture = Texture2D.blackTexture;
                }
                var go = new GameObject(id.Length > 0 ? "Cockpit " + id : mesh.name);
                go.transform.SetParent(deck, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                // Preserve source renderOrder/queue and insertion order when this
                // camera's cockpit is redrawn after the image-effect composite.
                int insert = orderedRenderers.FindIndex(r => r.sharedMaterial.renderQueue > material.renderQueue);
                if (insert < 0)
                {
                    orderedRenderers.Add(renderer);
                    orderedMeshes.Add(mesh);
                }
                else
                {
                    orderedRenderers.Insert(insert, renderer);
                    orderedMeshes.Insert(insert, mesh);
                }
            }
            deck.gameObject.SetActive(false);
        }

        // Browser _visuals.js hides COCK for base+mask and draws it only AFTER
        // the glow composite. Only this camera's original cockpit is withheld;
        // world meshes, screen textures, gear lamps and render queues are unchanged.
        public bool WithholdForComposite()
        {
            if (withheldForComposite || !deck || !deck.gameObject.activeInHierarchy) return false;
            preCompositeEnabled.Clear();
            foreach (var renderer in orderedRenderers)
            {
                bool visible = renderer && renderer.enabled;
                preCompositeEnabled.Add(visible);
                if (visible) renderer.enabled = false;
            }
            withheldForComposite = true;
            return true;
        }

        public void RestoreAfterComposite()
        {
            if (!withheldForComposite) return;
            for (int i = 0; i < orderedRenderers.Count; i++)
                if (orderedRenderers[i]) orderedRenderers[i].enabled = preCompositeEnabled[i];
            withheldForComposite = false;
        }

        public int OverlayRendererCount => orderedRenderers.Count;
        public MeshRenderer OverlayRenderer(int index) =>
            deck && deck.gameObject.activeInHierarchy && preCompositeEnabled.Count == orderedRenderers.Count
                && preCompositeEnabled[index] && orderedRenderers[index]
                ? orderedRenderers[index] : null;
        public Mesh OverlayMesh(int index) =>
            OverlayRenderer(index) && index < orderedMeshes.Count ? orderedMeshes[index] : null;

        public static float Fit(float fov, float aspect)
        {
            float half = Mathf.Tan(fov * Mathf.PI / 360) * 2.55f;
            return Mathf.Min(1, half / 1.78f, half * aspect / 2.55f);
        }

        public void Draw(bool visible, Camera camera, bool engineOff, bool gearDown)
        {
            if (!visible && !initialized)
                return;
            Initialize();
            deck.gameObject.SetActive(visible);
            if (!visible)
                return;
            float fit = Fit(camera.fieldOfView, camera.aspect);
            deck.localScale = new Vector3(fit, fit, 1);
            lamps["engine"]
                .SetColor("_Color", engineOff ? NativeUiTheme.Danger : NativeUiTheme.Secondary);
            lamps["gear"]
                .SetColor("_Color", gearDown ? NativeUiTheme.Gold : NativeUiTheme.BorderSubtle);
        }

        public void BindScreen(string id, Texture texture)
        {
            Initialize();
            if (!screens.TryGetValue(id, out var material))
                throw new ArgumentException("Unknown original cockpit screen", nameof(id));
            material.mainTexture = texture ? texture : Texture2D.blackTexture;
        }

        public void Hide()
        {
            if (deck)
                deck.gameObject.SetActive(false);
        }

        public void Release()
        {
            RestoreAfterComposite();
            preCompositeEnabled.Clear();
            orderedRenderers.Clear();
            orderedMeshes.Clear();
            foreach (var mesh in meshes)
                OwnedUnityResources.Release(mesh);
            foreach (var material in materials)
                OwnedUnityResources.Release(material);
            meshes.Clear();
            materials.Clear();
            screens.Clear();
            lamps.Clear();
            if (deck)
                OwnedUnityResources.Release(deck.gameObject);
            deck = null;
            initialized = false;
        }

        void OnDestroy() => Release();
    }
}
