using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    public sealed class WorldView : MonoBehaviour
    {
        GameObject root,
            shipRoot,
            station;
        public Camera FlightCamera;

        public void BindCockpitScreen(string id, Texture texture) =>
            cockpitView.BindScreen(id, texture);

        CockpitView cockpitView;
        readonly Dictionary<int, Transform> ships = new Dictionary<int, Transform>();
        readonly Dictionary<int, string> keys = new Dictionary<int, string>();
        Material ownedSkybox,
            priorSkybox;

        // Rewire predecessors if an older view is torn down while another view owns the sky.
        static readonly Dictionary<Material, Material> skyPredecessors =
            new Dictionary<Material, Material>();
        Transform whale;
        Transform[] hubMotion;
        JArray motion;
        Quaternion cameraRotation;
        bool cameraReady,
            initialized,
            disposed;
        public bool Cockpit;
        public float BaseFov = 70;
        public double OriginX,
            OriginY,
            OriginZ;

        public static Vector3 Position(V3 p) => new Vector3((float)p.X, (float)p.Y, (float)-p.Z);

        public static Quaternion Rotation(Q4 q) =>
            new Quaternion((float)-q.X, (float)-q.Y, (float)q.Z, (float)q.W);

        public Vector3 Relative(V3 p) => Position(p - new V3(OriginX, OriginY, OriginZ));

        void Awake()
        {
            if (initialized)
                return;
            initialized = true;
            var camera = new GameObject("QUB3 flight camera");
            FlightCamera = camera.AddComponent<Camera>();
            FlightCamera.nearClipPlane = .5f;
            FlightCamera.farClipPlane = 12000;
            FlightCamera.fieldOfView = 70;
            FlightCamera.clearFlags = CameraClearFlags.Skybox;
            FlightCamera.cullingMask &= ~((1 << 28) | (1 << 29)); // Collection preview / cockpit RT layers.
            camera.AddComponent<AudioListener>();
            cockpitView = camera.AddComponent<CockpitView>();
            // Source colors are deliberately unmanaged, as in Three's LinearSRGB output.
            Shader.SetGlobalVector("_Qub3SunDirection", new Vector4(.6f, .7f, .4f, 0).normalized);
            // Basic browser mode still enables local directional shadows independently of enhanced VFX.
            var sunlight = new GameObject("Original sunlight shadows").AddComponent<Light>();
            sunlight.transform.SetParent(transform, false);
            sunlight.type = LightType.Directional;
            sunlight.transform.rotation = Quaternion.LookRotation(
                -new Vector3(.6f, .7f, .4f),
                Vector3.up
            );
            sunlight.intensity = 1;
            sunlight.shadows = LightShadows.Soft;
            sunlight.shadowStrength = 1;
            sunlight.shadowBias = .08f;
            sunlight.shadowNormalBias = .4f;
            sunlight.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
            QualitySettings.pixelLightCount = Math.Max(1, QualitySettings.pixelLightCount);
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 90;
            QualitySettings.shadowCascades = 2;
            FlightCamera.renderingPath = RenderingPath.Forward;
            Shader.SetGlobalColor("_Qub3SunColor", OriginalArt.ColorOf("#d5edff") * 1.25f);
            Shader.SetGlobalColor("_Qub3HemiSky", OriginalArt.ColorOf("#9cc0ff") * .8f);
            Shader.SetGlobalColor("_Qub3HemiGround", OriginalArt.ColorOf("#3a2430") * .8f);
            Shader.SetGlobalColor("_Qub3Ambient", OriginalArt.ColorOf("#30384a") * .6f);
            Shader.SetGlobalColor("_Qub3Fog", OriginalArt.ColorOf("#091523"));
            var panorama = Resources.Load<Texture2D>("OriginalArt/hub-sky");
            if (panorama)
            {
                priorSkybox = RenderSettings.skybox;
                var sky = ownedSkybox = new Material(Shader.Find("QUB3/OriginalSky"));
                skyPredecessors.Add(sky, priorSkybox);
                sky.SetTexture("_MainTex", panorama);
                sky.SetTexture("_StarMap", Resources.Load<Texture2D>("OriginalArt/stars"));
                RenderSettings.skybox = sky;
            }
        }

#if UNITY_EDITOR
        // Ordinary MonoBehaviours need not receive Awake/OnDestroy in Edit mode.
        // Exercise the same runtime paths without enabling ExecuteAlways on game rendering.
        public void InitializeForEditorChecks() => Awake();

        public void DisposeForEditorChecks() => OnDestroy();
#endif

        public void Clear()
        {
            if (cockpitView)
                cockpitView.Hide();
            if (root)
            {
                foreach (var owner in root.GetComponentsInChildren<OwnedUnityResources>(true))
                    owner.ReleaseMeshes();
                OwnedUnityResources.Release(root);
            }
            if (shipRoot)
                OwnedUnityResources.Release(shipRoot);
            root = shipRoot = station = null;
            ships.Clear();
            keys.Clear();
            whale = null;
            hubMotion = null;
            cameraReady = false;
            OriginX = OriginY = OriginZ = 0;
        }

        public void Build(World world)
        {
            Clear();
            root = new GameObject("Original Hub art");
            shipRoot = new GameObject("Replicated voxel ships");
            station = OriginalArt.Spawn("hub", root.transform);
            var manifest = JObject.Parse(Resources.Load<TextAsset>("OriginalArt/manifest").text);
            motion = (JArray)manifest["hubMotion"];
            hubMotion = new Transform[motion.Count];
            for (int i = 0; i < motion.Count; i++)
                hubMotion[i] = OriginalArt
                    .Spawn((string)motion[i]["name"], root.transform)
                    .transform;
            for (int i = 0; i < motion.Count; i++)
            {
                int parent = (int)motion[i]["parent"];
                if (parent >= 0)
                    hubMotion[i].SetParent(hubMotion[parent], false);
            }
            foreach (var body in world.Bodies)
            {
                if (body.Kind != "voxels")
                    continue;
                var cells = new List<OriginalArt.Cell>();
                var pal = new[]
                {
                    new Color(.42f, .45f, .5f),
                    new Color(.2f, .22f, .26f),
                    new Color(1, .82f, .45f),
                    new Color(.17f, .14f, .12f),
                    new Color(.9f, .32f, .14f),
                };
                for (int i = 0; i < body.Voxels.Count; i += 4)
                {
                    int x = body.Voxels[i],
                        y = body.Voxels[i + 1],
                        z = body.Voxels[i + 2],
                        t = body.Voxels[i + 3];
                    bool gl = t == 2 || t == 4;
                    float j = gl ? 1 : .85f + (OriginalArt.Hash(x, y, z) % 7) * .03f;
                    cells.Add(
                        new OriginalArt.Cell
                        {
                            X = x,
                            Y = y,
                            Z = z,
                            Color = pal[t] * j,
                            Glow = gl,
                        }
                    );
                }
                var hulk = OriginalArt.Voxels(
                    "Original derelict " + body.Id,
                    cells,
                    (float)world.VoxelSize,
                    Vector3.zero,
                    root.transform
                );
                // Only this direct Voxels result is unique; Ship/Spawn clones use cached meshes.
                hulk.AddComponent<OwnedUnityResources>().CaptureMeshes();
                hulk.transform.position = Relative(body.Position);
            }
            foreach (JObject gate in world.Gates)
            {
                var g = new GameObject("Gate to " + gate["to"]);
                g.transform.SetParent(root.transform, false);
                g.transform.position = Relative(FlightState.Vector(gate["p"]));
                var line = g.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.loop = true;
                line.positionCount = 64;
                line.startWidth = line.endWidth = 2;
                line.sharedMaterial = OriginalArt.Glow;
                line.startColor = line.endColor = OriginalArt.ColorOf("#3ee8d2");
                for (int i = 0; i < 64; i++)
                {
                    float a = i * Mathf.PI * 2 / 64;
                    line.SetPosition(i, new Vector3(Mathf.Cos(a) * 45, Mathf.Sin(a) * 45, 0));
                }
            }
        }

        public void Draw(Game game, V3 visualPosition, double now)
        {
            if (!root)
                return;
            var state = game.Predictor.State;
            if (ownedSkybox && RenderSettings.skybox == ownedSkybox)
                ownedSkybox.SetFloat(
                    "_Angle",
                    (float)(Time.realtimeSinceStartupAsDouble % 1800 / 1800 * Math.PI * 2)
                );
            // Wire simulation remains double precision. Only presentation is rebased, and every draw uses the same origin.
            var p = state.Position;
            if ((p - new V3(OriginX, OriginY, OriginZ)).Length > 4000)
            {
                var old = new V3(OriginX, OriginY, OriginZ);
                OriginX = p.X;
                OriginY = p.Y;
                OriginZ = p.Z;
                root.transform.position -= Position(p - old);
            }
            Vector3 local = Relative(visualPosition);
            foreach (var pair in game.Ships)
            {
                var info = pair.Value;
                int stage =
                    info.HpMax > 0
                        ? Mathf.Clamp((int)((1 - (float)info.Hp / info.HpMax) * 4), 0, 3)
                        : 0;
                string signature =
                    (info.Loadout?.ToString(Newtonsoft.Json.Formatting.None) ?? info.Hull)
                    + "/"
                    + stage
                    + "/"
                    + info.Npc;
                if (!ships.TryGetValue(pair.Key, out var t) || keys[pair.Key] != signature)
                {
                    if (t)
                        Destroy(t.gameObject);
                    GameObject obj =
                        info.Npc == "guardian" || info.Npc == "dreadnought"
                            ? OriginalArt.Spawn(info.Npc, shipRoot.transform)
                            : OriginalArt.Ship(info.Loadout, stage, shipRoot.transform);
                    if (info.Npc != "guardian" && info.Npc != "dreadnought")
                        LandingGear.Build(obj, info.Loadout, stage);
                    t = obj.transform;
                    ships[pair.Key] = t;
                    keys[pair.Key] = signature;
                }
                var pose = info.Pose(now);
                var gear = t.GetComponent<LandingGear>();
                if (gear)
                    gear.Show(
                        pair.Key == game.You ? state.GearDown : pose?.GearDown == true,
                        Time.unscaledDeltaTime
                    );
                if (pair.Key == game.You)
                {
                    t.gameObject.SetActive(!Cockpit);
                    t.position = local;
                    t.rotation = Rotation(state.Rotation);
                }
                else if (pose != null)
                {
                    t.gameObject.SetActive(pose.Alive);
                    t.position = Relative(pose.P);
                    t.rotation = Rotation(pose.Q);
                }
            }
            var removed = new List<int>();
            foreach (var item in ships)
                if (!game.Ships.ContainsKey(item.Key))
                {
                    Destroy(item.Value.gameObject);
                    removed.Add(item.Key);
                }
            foreach (int id in removed)
            {
                ships.Remove(id);
                keys.Remove(id);
            }
            var rotation = Rotation(state.Rotation);
            if (!cameraReady)
            {
                cameraRotation = rotation;
                cameraReady = true;
            }
            float cameraBlend = 1 - Mathf.Exp(-Mathf.Min(Time.unscaledDeltaTime, .1f) * 9);
            cameraRotation = Cockpit
                ? rotation
                : Quaternion.Slerp(cameraRotation, rotation, cameraBlend);
            float radius = (float)state.Radius;
            FlightCamera.transform.position =
                local
                + cameraRotation
                    * (
                        Cockpit
                            ? new Vector3(0, radius * .22f, radius * .15f)
                            : new Vector3(0, radius + 1.7f, -(radius * 3.1f + 7.5f))
                    );
            // The live chase camera looks forward, not back at the ship's center.
            FlightCamera.transform.rotation = cameraRotation;
            FlightCamera.fieldOfView = Mathf.Lerp(
                FlightCamera.fieldOfView,
                state.Boosting ? Mathf.Min(110, BaseFov + 10) : BaseFov,
                1 - Mathf.Exp(-Time.unscaledDeltaTime * 4)
            );
            cockpitView.Draw(Cockpit, FlightCamera, state.EngineOff, state.GearDown);
            double seconds = game.ServerMilliseconds(now) / 1000;
            for (int i = 0; i < hubMotion.Length; i++)
            {
                var m = motion[i];
                float speed = (float)m["speed"];
                if (speed != 0)
                    hubMotion[i].localRotation = Quaternion.Euler(
                        0,
                        (float)(-seconds * speed * 180 / Math.PI % 360),
                        0
                    );
                else
                {
                    float y = (float)(-420 + (seconds * 14 + (int)m["lift"] * 110) % 1320),
                        r = 230 - Mathf.Abs(y - 250) * 212 / 750 + 9,
                        a = (float)m["angle"];
                    hubMotion[i].localPosition = new Vector3(
                        Mathf.Sin(a) * r,
                        y,
                        -Mathf.Cos(a) * r
                    );
                }
            }
            if (game.Whale != null)
            {
                if (!whale)
                    whale = OriginalArt.Spawn("whale", root.transform).transform;
                whale.gameObject.SetActive(true);
                whale.position = Relative(FlightState.Vector(game.Whale["p"]));
                var d = Position(FlightState.Vector(game.Whale["dir"]));
                if (d.sqrMagnitude > .001f)
                    whale.rotation = Quaternion.LookRotation(d, Vector3.up);
            }
            else if (whale)
                whale.gameObject.SetActive(false);
        }

        public void Labels(Game game)
        {
            if (!FlightCamera || !game.Playing)
                return;
            var occupied = new List<Rect>();
            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You)
                    continue;
                var s = pair.Value.Pose(Time.realtimeSinceStartupAsDouble);
                if (s == null || !s.Alive)
                    continue;
                double distance = (s.P - game.Predictor.State.Position).Length;
                if (distance > 3500)
                    continue;
                var point = FlightCamera.WorldToScreenPoint(Relative(s.P));
                if (point.z < 0)
                    continue;
                if (point.x < 0 || point.x > Screen.width || point.y < 0 || point.y > Screen.height)
                    continue;
                var label = new Rect(point.x - 100, Screen.height - point.y - 32, 220, 28);
                bool overlaps = false;
                foreach (var prior in occupied)
                    if (prior.Overlaps(label))
                    {
                        overlaps = true;
                        break;
                    }
                if (overlaps)
                    continue;
                occupied.Add(label);
                GUI.color = OriginalArt.ColorOf("#3ee8d2");
                GUI.Label(
                    new Rect(point.x - 100, Screen.height - point.y - 32, 220, 28),
                    pair.Value.Name + " · " + Math.Round(distance) + "m"
                );
            }
            GUI.color = Color.white;
        }

        void OnDestroy()
        {
            if (disposed)
                return;
            disposed = true;
            Clear();
            if (FlightCamera)
                OwnedUnityResources.Release(FlightCamera.gameObject);
            if (ownedSkybox)
            {
                priorSkybox = skyPredecessors[ownedSkybox];
                foreach (var sky in new List<Material>(skyPredecessors.Keys))
                    if (sky != ownedSkybox && skyPredecessors[sky] == ownedSkybox)
                        skyPredecessors[sky] = priorSkybox;
                if (RenderSettings.skybox == ownedSkybox)
                    RenderSettings.skybox = priorSkybox;
                skyPredecessors.Remove(ownedSkybox);
                OwnedUnityResources.Release(ownedSkybox);
                ownedSkybox = priorSkybox = null;
            }
        }
    }
}
