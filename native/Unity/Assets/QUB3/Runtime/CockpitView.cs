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
        Transform pilotStickRoot;
        Transform pilotStickPivot;
        Vector3 stickEuler;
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
            BuildFirstPersonPilotStick();
            deck.gameObject.SetActive(false);
            if (pilotStickRoot) pilotStickRoot.gameObject.SetActive(false);
        }

        // Sleek 1st-person HOTAS flight stick + gloved pilot hand anchored low in the cockpit
        // (sibling of deck so original 124-mesh deck geometry stays untouched, below all 5 MFD screens)
        // that tilts smoothly with live pitch/yaw/roll telemetry.
        void BuildFirstPersonPilotStick()
        {
            var rootObj = new GameObject("Cockpit Pilot Stick Root");
            rootObj.transform.SetParent(transform, false);
            pilotStickRoot = rootObj.transform;

            var pivotObj = new GameObject("Cockpit Pilot Stick Pivot");
            pivotObj.transform.SetParent(pilotStickRoot, false);
            pivotObj.transform.localPosition = new Vector3(0f, -1.28f, 1.62f);
            pilotStickPivot = pivotObj.transform;

            var cells = new List<OriginalArt.Cell>();
            Color gripCol = new Color(0.11f, 0.14f, 0.19f, 1f);
            Color gloveCol = new Color(0.18f, 0.22f, 0.29f, 1f);
            Color cuffCol = new Color(0.32f, 0.39f, 0.48f, 1f);
            Color trimGlow = new Color(0.24f, 0.94f, 1f, 1f);
            void Put(int x, int y, int z, Color c, bool glow = false) =>
                cells.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Color = c, Glow = glow });

            // Stick shaft & ergonomic grip
            for (int y = 0; y <= 5; y++)
            {
                Put(0, y, 0, gripCol);
                if (y >= 2 && y <= 4) Put(0, y, -1, gripCol);
            }
            Put(0, 5, -1, trimGlow, true); // thumb trigger LED
            // Pilot gloved hand wrapping grip + forearm cuff angling down-right
            for (int y = 1; y <= 3; y++)
            {
                Put(1, y, 0, gloveCol);
                Put(-1, y, 0, gloveCol);
                Put(1, y, -1, gloveCol);
            }
            Put(2, 0, 1, gloveCol);
            Put(3, -1, 2, cuffCol);
            Put(4, -2, 3, cuffCol);
            Put(3, -1, 1, trimGlow, true); // wrist telemetry strip

            var stickObj = OriginalArt.Voxels("Cockpit pilot hand", cells, 0.055f, Vector3.zero, pilotStickPivot);
            foreach (var r in stickObj.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                var mf = r.GetComponent<MeshFilter>();
                if (mf && mf.sharedMesh)
                {
                    if (r.sharedMaterial) r.sharedMaterial.renderQueue = 3090;
                    orderedRenderers.Add(r);
                    orderedMeshes.Add(mf.sharedMesh);
                }
            }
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

        public void Draw(bool visible, Camera camera, bool engineOff, bool gearDown,
            float pitchRate = 0f, float yawRate = 0f, float rollRate = 0f)
        {
            if (!visible && !initialized)
                return;
            Initialize();
            deck.gameObject.SetActive(visible);
            if (pilotStickRoot) pilotStickRoot.gameObject.SetActive(visible);
            if (!visible)
                return;
            float fit = Fit(camera.fieldOfView, camera.aspect);
            deck.localScale = new Vector3(fit, fit, 1);
            if (pilotStickRoot) pilotStickRoot.localScale = new Vector3(fit, fit, 1);
            if (pilotStickPivot)
            {
                Vector3 target = new Vector3(
                    Mathf.Clamp(-pitchRate * 14f, -18f, 18f),
                    Mathf.Clamp(yawRate * 10f, -14f, 14f),
                    Mathf.Clamp(-rollRate * 16f, -22f, 22f));
                stickEuler = Vector3.Lerp(stickEuler, target, Mathf.Clamp01(Time.unscaledDeltaTime * 12f));
                pilotStickPivot.localEulerAngles = stickEuler;
            }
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
            if (pilotStickRoot)
                pilotStickRoot.gameObject.SetActive(false);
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
            if (pilotStickRoot)
                OwnedUnityResources.Release(pilotStickRoot.gameObject);
            deck = null;
            pilotStickRoot = null;
            pilotStickPivot = null;
            initialized = false;
        }

        void OnDestroy() => Release();
    }
}
