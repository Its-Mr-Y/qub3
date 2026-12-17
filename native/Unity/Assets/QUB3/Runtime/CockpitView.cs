using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using Qub3.Native;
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
        readonly DashboardMotion motion = new DashboardMotion();
        Transform controls, leftRail, rightRail, leftGrip, rightGrip;
        Transform mount, shelf, figure, spring, hips;
        DashboardMotionLayout.Envelope envelope;
        Material gripMaterial, enamelMaterial;
        string currentLook, currentFigure;
        float layoutAspect;
        int flightFrame = -1;
        bool fittingsFailed;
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

        // Siblings of the frozen 124-mesh deck. The shader and queues are private:
        // never modify OriginalArt.Lit/Glow (shared with every ship in the world).
        void InitializeControls()
        {
            var shader = Resources.Load<Shader>("Shaders/DashboardMotion");
            if (!shader) throw new InvalidOperationException("Dashboard shader unavailable");
            int queue = orderedRenderers[orderedRenderers.Count - 1].sharedMaterial.renderQueue + 1;
            gripMaterial = new Material(shader) { renderQueue = queue };
            materials.Add(gripMaterial);
            enamelMaterial = new Material(shader) { renderQueue = queue + 1 };
            materials.Add(enamelMaterial);
            enamelMaterial.SetFloat("_Enamel", 1);
            controls = new GameObject("Cockpit pilot controls").transform;
            controls.SetParent(transform, false);
            leftRail = Rail("Port grip", -45);
            rightRail = Rail("Starboard grip", 45);
            mount = Rail("Dashboard mount", 45);
        }

        Transform Rail(string name, float yaw)
        {
            var rail = new GameObject(name).transform;
            rail.SetParent(controls, false);
            rail.localRotation = Quaternion.Euler(0, yaw, 0);
            return rail;
        }

        void Register(Transform root, Material material)
        {
            if (!root) return;
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                orderedRenderers.Add(renderer);
                orderedMeshes.Add(renderer.GetComponent<MeshFilter>().sharedMesh);
            }
        }

        static void Retire(Transform part)
        {
            if (!part) return;
            part.gameObject.SetActive(false); // Destroy is deferred during play
            OwnedUnityResources.Release(part.gameObject);
        }

        void UnregisterFittings()
        {
            RestoreAfterComposite();
            preCompositeEnabled.Clear();
            orderedRenderers.RemoveRange(meshes.Count, orderedRenderers.Count - meshes.Count);
            orderedMeshes.RemoveRange(meshes.Count, orderedMeshes.Count - meshes.Count);
        }

        void Equip(string look, string dashboard)
        {
            if (!controls) InitializeControls();
            if (!PilotStyle.Valid(look)) look = PilotStyle.DefaultLook;
            if (currentLook == look && currentFigure == dashboard) return;
            UnregisterFittings();
            if (currentLook != look)
            {
                Retire(leftGrip);
                Retire(rightGrip);
                leftGrip = DashboardMotionHands.Grip(leftRail, look, -1);
                rightGrip = DashboardMotionHands.Grip(rightRail, look, 1);
                currentLook = look;
            }
            if (currentFigure != dashboard)
            {
                Retire(figure);
                Retire(shelf);
                figure = shelf = spring = hips = null;
                if (dashboard != PilotStyle.None)
                {
                    var model = DashboardArt.Build(mount, dashboard);
                    if (model)
                    {
                        figure = model.transform;
                        spring = figure.Find("Spring");
                        hips = spring.Find("Hips");
                        shelf = DashboardMotionHands.Shelf(mount);
                        float yaw = dashboard == "whale" ? -9 : dashboard == "hub" ? 12
                            : dashboard == "hula" ? -5 : 21;
                        figure.localRotation = Quaternion.Euler(0, 180 + yaw, 0);
                        MeasureFigure();
                    }
                }
                currentFigure = dashboard;
            }
            Register(leftGrip, gripMaterial);
            Register(rightGrip, gripMaterial);
            Register(shelf, gripMaterial);
            Register(figure, enamelMaterial);
            layoutAspect = -1;
        }

        void MeasureFigure()
        {
            envelope = default;
            // Rigid pieces in DashboardArt have translation-only pivots at rest.
            var points = new List<Vector3>();
            foreach (var filter in figure.GetComponentsInChildren<MeshFilter>(true))
            {
                bool waist = filter.transform == hips;
                bool sprung = waist || filter.transform == spring;
                filter.sharedMesh.GetVertices(points);
                foreach (var point in points)
                {
                    var offset = waist ? point + hips.localPosition : point;
                    var p = figure.localRotation * (sprung ? offset + spring.localPosition : offset);
                    envelope.Include(new V3(p.x, p.y, p.z), sprung ? offset.magnitude : 0,
                        waist ? point.magnitude : 0);
                }
            }
        }

        static void PositionRail(Transform rail, double x, double y, float depth)
        {
            rail.localPosition = new Vector3((float)x, (float)y, 1) * depth;
            rail.localScale = new Vector3(.70710678f, 1, .70710678f) * depth;
        }

        void Layout(float aspect)
        {
            if (layoutAspect == aspect) return;
            layoutAspect = aspect;
            var layout = new DashboardMotionLayout(aspect);
            PositionRail(leftRail, -layout.GripX, DashboardMotionLayout.GripY, 1.4f);
            PositionRail(rightRail, layout.GripX, DashboardMotionLayout.GripY, 1.4f);
            leftGrip.localScale = rightGrip.localScale = Vector3.one * (float)layout.GripScale;
            if (!figure) return;
            PositionRail(mount, layout.MountX, DashboardMotionLayout.Deck, 1.8f);
            figure.localScale = Vector3.one * (float)envelope.Scale(layout.Width);
            float width = (float)layout.Width * .066f;
            shelf.localScale = new Vector3(width, .02f, width);
            shelf.localPosition = Vector3.down * .01f;
        }

        static Quaternion Rotation(V3 degrees)
        {
            var axis = new Vector3((float)degrees.X, (float)degrees.Y, (float)degrees.Z);
            return axis.sqrMagnitude > 1e-8f ? Quaternion.AngleAxis(axis.magnitude, axis) : Quaternion.identity;
        }

        void Pose(V3 grip)
        {
            var pose = Rotation(grip);
            leftGrip.localRotation = Quaternion.Inverse(leftRail.localRotation) * pose * leftRail.localRotation;
            rightGrip.localRotation = Quaternion.Inverse(rightRail.localRotation) * pose * rightRail.localRotation;
            if (!spring) return;
            var facing = mount.localRotation * figure.localRotation;
            spring.localRotation = Quaternion.Inverse(facing) * Rotation(motion.Tilt) * facing;
            if (hips) hips.localRotation = Rotation(motion.Hips);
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
                && preCompositeEnabled[index] && orderedRenderers[index] && orderedRenderers[index].gameObject.activeInHierarchy
                ? orderedRenderers[index] : null;
        public Mesh OverlayMesh(int index) =>
            OverlayRenderer(index) && index < orderedMeshes.Count ? orderedMeshes[index] : null;

        public static float Fit(float fov, float aspect)
        {
            float half = Mathf.Tan(fov * Mathf.PI / 360) * 2.55f;
            return Mathf.Min(1, Mathf.Min(half / 1.78f, half * aspect / 2.55f));
        }

        public void Draw(bool visible, Camera camera, Game game, double now, bool motionPaused)
        {
            if (!visible || game == null) { Hide(); return; }
            flightFrame = Time.frameCount;
            var state = game.Predictor.State;
            string hull = game.Ships.TryGetValue(game.You, out var own) ? own.Hull : null;
            string dashboard = game.Station.Dashboard(hull);
            bool active = !fittingsFailed && !motionPaused && game.WorldPresentationCurrent && game.LocalAlive
                && !game.Docked && !state.Parked && Time.timeScale > 0;
            motion.Frame(active ? game.Predictor : null, game.Generation, game.WorldEpoch,
                game.MatchMid, game.You, hull, dashboard, now);
            Present(camera, state.EngineOff, state.GearDown, game.Station.PilotLook, dashboard, motion.Grip);
        }

        // Standalone editor / instrument checks have no live prediction timeline.
        public void Draw(bool visible, Camera camera, bool engineOff, bool gearDown,
            float pitchRate = 0f, float yawRate = 0f, float rollRate = 0f,
            string look = PilotStyle.DefaultLook, string dashboard = PilotStyle.None)
        {
            if (!visible) { Hide(); return; }
            flightFrame = -1;
            motion.Stop();
            Present(camera, engineOff, gearDown, look, dashboard,
                DashboardMotion.GripTarget(new V3(pitchRate, yawRate, rollRate)));
        }

        void Present(Camera camera, bool engineOff, bool gearDown, string look, string dashboard, V3 grip)
        {
            Initialize();
            deck.gameObject.SetActive(true);
            float fit = Fit(camera.fieldOfView, camera.aspect);
            deck.localScale = new Vector3(fit, fit, 1);
            lamps["engine"]
                .SetColor("_Color", engineOff ? NativeUiTheme.Danger : NativeUiTheme.Secondary);
            lamps["gear"]
                .SetColor("_Color", gearDown ? NativeUiTheme.Gold : NativeUiTheme.BorderSubtle);
            if (fittingsFailed) return;
            try
            {
                Equip(look, dashboard);
                controls.gameObject.SetActive(true);
                controls.localScale = deck.localScale;
                Layout(camera.aspect);
                Pose(grip);
            }
            catch (Exception error)
            {
                // A bad art resource must not fault WorldView.Draw or the original instruments.
                fittingsFailed = true;
                motion.Stop();
                UnregisterFittings();
                Retire(controls);
                controls = null;
                Debug.LogWarning("Cockpit fittings disabled: " + error.Message);
            }
        }

        public void BindScreen(string id, Texture texture)
        {
            Initialize();
            if (!screens.TryGetValue(id, out var material))
                throw new ArgumentException("Unknown original cockpit screen", nameof(id));
            material.mainTexture = texture ? texture : Texture2D.blackTexture;
        }

        void LateUpdate()
        {
            // No further Draw after leaving a match or losing the transport.
            if (flightFrame >= 0 && flightFrame != Time.frameCount) Hide();
        }

        public void Hide()
        {
            flightFrame = -1;
            motion.Stop();
            RestoreAfterComposite();
            if (deck) deck.gameObject.SetActive(false);
            if (controls) controls.gameObject.SetActive(false);
        }

        public void Release()
        {
            RestoreAfterComposite();
            preCompositeEnabled.Clear();
            motion.Stop();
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
            Retire(deck);
            Retire(controls);
            deck = controls = leftRail = rightRail = leftGrip = rightGrip = null;
            mount = shelf = figure = spring = hips = null;
            gripMaterial = enamelMaterial = null;
            currentLook = currentFigure = null;
            flightFrame = -1;
            initialized = fittingsFailed = false;
        }

        void OnDisable() => Hide();
        void OnDestroy() => Release();
    }
}
