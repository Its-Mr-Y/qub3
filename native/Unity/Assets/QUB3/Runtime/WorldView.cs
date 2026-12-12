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
        public SourceFreecam Freecam { get; set; }

        public void BindCockpitScreen(string id, Texture texture) =>
            cockpitView.BindScreen(id, texture);

        CockpitView cockpitView;
        readonly Dictionary<int, Transform> ships = new Dictionary<int, Transform>();
        readonly Dictionary<int, RemoteShip> boundActors = new Dictionary<int, RemoteShip>();
        readonly Dictionary<int, int> combatAudioDrawSpawns = new Dictionary<int, int>();
        SectorSky sky;
        ArenaBeaconView beaconView;
        SectorClouds cloudView;
        SectorGateVisual gateView;
        SourceRaceView raceView;
        CombatView combatView;
        ShipFxView shipFx;
        ShipSurfaceView shipSurface;
        ShipShieldView shipShield;
        ShipLiveryView shipLivery;
        bool enhancedGraphics = true;
        public bool EnhancedGraphics
        {
            get => enhancedGraphics;
            set
            {
                if (enhancedGraphics == value) return;
                enhancedGraphics = value;
                shipShield?.ModeChanged(); // source setVisualMode resets every hit/lastShield
            }
        }
        Game trackedGame;
        double remoteFrameSeconds;
        int remoteFrameGeneration, remoteFrameMid, remoteFrameSpawn;
        long remoteFrameEpoch;
        bool remoteFrameReady;
        readonly Dictionary<Transform, V3> fixedBodies = new Dictionary<Transform, V3>();
        WhaleView whaleView;
        Transform[] hubMotion;
        JArray motion;
        SectorView sectorView;
        string sectorName = "hub";
        public bool VisualReady => root && gateView && cloudView != null
            && sky && sky.IsBuilt && (sectorView == null || sectorView.InitialReady);
        public int InitialGeometryCompleted => sectorView?.InitialCompleted ?? 0;
        public int InitialGeometryTotal => sectorView?.InitialTotal ?? 0;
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
            // The sky helper owns its unique material, sun and globals; shadows policy stays here.
            QualitySettings.pixelLightCount = Math.Max(1, QualitySettings.pixelLightCount);
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = 90;
            QualitySettings.shadowCascades = 2;
            FlightCamera.renderingPath = RenderingPath.Forward;
            sky = gameObject.AddComponent<SectorSky>();
            sky.Build("hub");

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
            if (FlightCamera)
            {
                FlightCamera.clearFlags = CameraClearFlags.SolidColor;
                FlightCamera.backgroundColor = new Color(.015f, .02f, .035f);
            }
            if (trackedGame != null)
            {
                trackedGame.VoxelChanged -= OnVoxelChanged;
                trackedGame = null;
            }
            cloudView?.Clear();
            cloudView = null;
            if (gateView)
            {
                gateView.Clear();
                OwnedUnityResources.Release(gateView.gameObject);
            }
            gateView = null;
            raceView?.Dispose();
            raceView = null;
            beaconView?.Dispose();
            beaconView = null;
            combatView?.Dispose();
            combatView = null;
            shipShield?.Dispose();
            shipShield = null;
            shipSurface?.Dispose();
            shipSurface = null;
            shipFx?.Dispose();
            shipFx = null;
            if (shipRoot) shipRoot.SetActive(false); // old FX teardown precedes root removal
            shipLivery?.Dispose(); // hide material owners before releasing sector livery clones
            shipLivery = null;
            whaleView?.Dispose(); // Hide/release owned VFX before Edit-mode parent destruction.
            whaleView = null;
            fixedBodies.Clear();
            if (root)
            {
                root.SetActive(false); // Play-mode Destroy is deferred; hide the old sector now.
                foreach (var owner in root.GetComponentsInChildren<OwnedUnityResources>(true))
                    owner.ReleaseMeshes();
                OwnedUnityResources.Release(root);
            }
            if (shipRoot)
            {
                shipRoot.SetActive(false);
                OwnedUnityResources.Release(shipRoot);
            }
            root = shipRoot = station = null;
            ships.Clear();
            boundActors.Clear();
            combatAudioDrawSpawns.Clear();
            hubMotion = null;
            motion = null;
            sectorView = null;
            cameraReady = false;
            remoteFrameReady = false;
            OriginX = OriginY = OriginZ = 0;
        }

        public void Build(World world)
        {
            Clear();
            try
            {
                sectorName = string.IsNullOrEmpty(world.Sector) ? "hub" : world.Sector;
                bool arena = world.CompetitiveArena && CompetitiveMatchState.Arena(sectorName);
                if (!arena && sectorName != "hub" && sectorName != "haven" && sectorName != "drift" && sectorName != "rim")
                    throw new InvalidOperationException("Unrecognized authoritative world sector");
                root = new GameObject("Original " + sectorName + " art");
                shipRoot = new GameObject("Replicated voxel ships");
                var manifest = JObject.Parse(Resources.Load<TextAsset>("OriginalArt/manifest").text);
                if (sectorName == "hub")
                {
                    station = OriginalArt.Spawn("hub", root.transform);
                    motion = (JArray)manifest["hubMotion"];
                    hubMotion = new Transform[motion.Count];
                    for (int i = 0; i < motion.Count; i++)
                        hubMotion[i] = OriginalArt.Spawn((string)motion[i]["name"], root.transform).transform;
                    for (int i = 0; i < motion.Count; i++)
                    {
                        int parent = (int)motion[i]["parent"];
                        if (parent >= 0) hubMotion[i].SetParent(hubMotion[parent], false);
                    }
                }
                else
                    hubMotion = Array.Empty<Transform>();
                if (arena)
                {
                    if (sectorName == "dom") beaconView = new ArenaBeaconView(root.transform);
                    var ring = ArenaRingVisual.Build(root.transform);
                    fixedBodies.Add(ring.transform, new V3());
                }
                // Browser sectorLook(null): Hub panorama and stars, warm arena lighting.
                if (arena) sky.SetArena();
                else sky.SetSector(sectorName);
                foreach (var body in world.Bodies)
                {
                    if (body.Kind != "voxels" || body.SourceKind == "asteroid")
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
                    fixedBodies.Add(hulk.transform, body.Position);
                }
                if (sectorName != "hub")
                    sectorView = new SectorView(world, root, sectorName);
                raceView = new SourceRaceView(world.RaceCourse, transform, Relative);
                gateView = SectorGateVisual.Build(transform, world.Gates,
                    new V3(OriginX, OriginY, OriginZ));
                JArray exportedClouds;
                if (arena)
                {
                    if (world.Clouds == null || world.Clouds.Count != 0 || world.Gates == null || world.Gates.Count != 0)
                        throw new InvalidOperationException("Arena has no sector clouds or gates");
                    exportedClouds = new JArray();
                }
                else
                {
                    var cloudAsset = Resources.Load<TextAsset>("OriginalSectors/clouds");
                    if (!cloudAsset) throw new InvalidOperationException("Missing source cloud layout");
                    exportedClouds = JObject.Parse(cloudAsset.text)[sectorName] as JArray;
                    ValidateClouds(world.Clouds, exportedClouds, sectorName);
                }
                cloudView = new SectorClouds();
                cloudView.Build(transform, exportedClouds, OriginX, OriginY, OriginZ);
                FlightCamera.clearFlags = CameraClearFlags.Skybox;
                combatView = new CombatView();
                shipFx = new ShipFxView();
                shipSurface = new ShipSurfaceView();
                shipShield = new ShipShieldView();
                shipLivery = new ShipLiveryView();
            }
            catch
            {
                Clear(); // No partially built sector or unique mesh may survive a bad world/art export.
                throw;
            }
        }

        static void ValidateClouds(JArray actual, JArray source, string sector)
        {
            int count = sector == "hub" ? 0 : 16;
            if (actual == null || source == null || actual.Count != count || source.Count != count)
                throw new InvalidOperationException("Authoritative clouds differ from original source sector");
            for (int i = 0; i < count; i++)
            {
                var wire = (JObject)actual[i];
                var art = (JObject)source[i];
                if ((int)wire["id"] != (int)art["id"]
                    || (string)wire["kind"] != "gas"
                    || (FlightState.Vector(wire["p"]) - FlightState.Vector(art["center"])).Length > .001
                    || Math.Abs((double)wire["r"] - (double)art["radius"]) > .001)
                    throw new InvalidOperationException("Server cloud layout/source mismatch");
            }
        }

        void OnVoxelChanged(int fieldId, int cellIndex, bool removed) =>
            sectorView?.VoxelChanged(fieldId);

        public void Draw(Game game, V3 visualPosition, double now)
        {
            if (!root)
                return;
            var state = game.Predictor.State;
            remoteFrameSeconds = now; // Captured in NativeApp before Pump/fixed steps.
            remoteFrameGeneration = game.Generation;
            remoteFrameEpoch = game.WorldEpoch;
            remoteFrameMid = game.MatchMid;
            remoteFrameSpawn = game.Predictor.Spawn;
            remoteFrameReady = true;
            sky.Tick(Time.realtimeSinceStartupAsDouble);
            if (trackedGame != game)
            {
                if (trackedGame != null) trackedGame.VoxelChanged -= OnVoxelChanged;
                trackedGame = game;
                if (trackedGame != null) trackedGame.VoxelChanged += OnVoxelChanged;
            }
            // Wire simulation remains double precision. Only presentation is rebased, and every draw uses the same origin.
            var p = state.Position;
            if ((p - new V3(OriginX, OriginY, OriginZ)).Length > 4000)
            {
                OriginX = p.X;
                OriginY = p.Y;
                OriginZ = p.Z;
                var origin = new V3(OriginX, OriginY, OriginZ);
                // Hub station/motion are at source origin; non-Hub roots remain identity.
                root.transform.position = sectorName == "hub" ? Relative(new V3()) : Vector3.zero;
                foreach (var fixedBody in fixedBodies)
                    if (fixedBody.Key) fixedBody.Key.position = Relative(fixedBody.Value);
                sectorView?.Rebase(origin);
                gateView?.Rebase(origin);
                raceView?.Rebase(Relative);
                cloudView?.Rebase(OriginX, OriginY, OriginZ);
                shipFx?.Rebase();
            }
            Vector3 local = Relative(visualPosition);
            sectorView?.Tick(p);
            if (game.RaceSupported && ReferenceEquals(game.World.RaceCourse, game.Race.Track))
                raceView?.Tick(game.Race, now);
            beaconView?.Tick(game, Position(new V3(OriginX, OriginY, OriginZ)), FlightCamera, Time.unscaledDeltaTime);
            // Browser RAF dt, distinct from remote extrapolation and host fixed-step input.
            double shipFxFrameSeconds = ShipFxRules.BrowserFrameSeconds(Time.unscaledDeltaTime);
            shipFx?.BeginFrame(shipFxFrameSeconds);
            foreach (var pair in game.Ships)
            {
                var info = pair.Value;
                // Hidden/unknown remote actors must not allocate a mesh or show stale geometry.
                bool isLocal = pair.Key == game.You;
                RemoteSample pose = null;
                bool remoteVisible = !isLocal && game.TryRemotePose(pair.Key, now, out pose);
                if (!isLocal && !remoteVisible)
                {
                    combatAudioDrawSpawns.Remove(pair.Key);
                    shipFx?.Hide(pair.Key);
                    shipSurface?.Hide(pair.Key);
                    shipShield?.Hide(pair.Key);
                    if (ships.TryGetValue(pair.Key, out var concealed))
                        concealed.gameObject.SetActive(false);
                    continue;
                }
                int stage = info.Hp < 0 ? 0 : SectorActorVisual.DamageStage(info.Hp, info.AppearanceHpMax);
                Color teamColor = SectorActorVisual.TeamColor(info.Team, game.Ships[game.You].Team);
                // Numeric id reuse is not actor identity: discard the detached old mesh.
                if (ships.TryGetValue(pair.Key, out var oldTransform)
                    && (!boundActors.TryGetValue(pair.Key, out var oldActor)
                        || !ReferenceEquals(oldActor, info)))
                {
                    oldTransform.gameObject.SetActive(false);
                    Destroy(oldTransform.gameObject);
                    ships.Remove(pair.Key);
                    boundActors.Remove(pair.Key);
                    shipFx?.Hide(pair.Key);
                    shipSurface?.Hide(pair.Key);
                    shipShield?.Hide(pair.Key);
                }
                if (!ships.TryGetValue(pair.Key, out var t))
                {
                    var created = SectorActorVisual.Create(
                        info.Npc, info.Name, info.Loadout, stage, teamColor, info.Livery,
                        shipRoot.transform, BuildActorHull
                    );
                    t = created.transform;
                    ships[pair.Key] = t;
                    boundActors[pair.Key] = info;
                }
                var actor = t.GetComponent<SectorActorVisual>();
                actor.Configure(
                    info.Npc, info.Name, info.Loadout, stage, teamColor, info.Livery, BuildActorHull
                );
                var gear = actor.Gear;
                if (gear)
                    gear.Show(
                        pair.Key == game.You ? state.GearDown : (info.SnapshotFlags.Value & 8192) != 0,
                        (float)shipFxFrameSeconds
                    );
                if (pair.Key == game.You)
                {
                    t.gameObject.SetActive(game.LocalAlive && (!Cockpit || (Freecam?.Active ?? false)));
                    t.position = local;
                    t.rotation = Rotation(state.Rotation);
                }
                else if (remoteVisible)
                {
                    // Latest typed flags, world and actor identity were checked in Core.
                    t.gameObject.SetActive(true);
                    t.position = Relative(pose.P);
                    combatAudioDrawSpawns[pair.Key] = info.ScopeSpawn;
                    t.rotation = Rotation(pose.Q);
                }
                // Own double-precision prediction, or Core-admitted scoped sampled P/Q/V.
                // Never treat a missing remote throttle as zero or derive it from speed.
                // Own predicted cloak timer and latest typed remote bit128 hide emissions,
                // including allies whose scoped pose legitimately remains visible.
                bool surfaceReady = t.gameObject.activeSelf && (isLocal || ShipFxRules.RemoteReady(
                    info.SnapshotFlags, remoteVisible, pose?.Velocity.HasValue == true));
                if (surfaceReady)
                {
                    bool cloakedSurface = ShipSurfacePolicy.CloakBody(
                        true, isLocal, state.Skill.Cloak, info.SnapshotFlags);
                    shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);
                    shipShield?.Draw(pair.Key, info, actor, ShipVideoEffects.Combat(enhancedGraphics, !cloakedSurface), now, FlightCamera);
                    shipFx?.Draw(pair.Key, info, info.ScopeSpawn, actor, t, t.position, t.rotation,
                        FlightCamera, stage, isLocal ? (float)state.Radius :
                        (actor.Capital ? 0 : (float)OriginalArt.Catalog["hulls"][(string)info.Loadout["hull"]]["r"]),
                        isLocal ? (double?)state.Throttle : null,
                        isLocal ? state.Boosting : (info.SnapshotFlags.Value & 2) != 0,
                        isLocal ? state.EngineOff : (info.SnapshotFlags.Value & 4096) != 0,
                        isLocal ? ShipFxRules.OwnCloaked(state.Skill.Cloak) :
                            ShipFxRules.RemoteCloaked(info.SnapshotFlags),
                        shipFxFrameSeconds);
                }
                else { shipSurface?.Hide(pair.Key); shipShield?.Hide(pair.Key); shipFx?.Hide(pair.Key); }
            }
            var removed = new List<int>();
            foreach (var item in ships)
                if (!game.Ships.ContainsKey(item.Key))
                {
                    item.Value.gameObject.SetActive(false);
                    shipFx?.Hide(item.Key);
                    shipSurface?.Hide(item.Key);
                    shipShield?.Hide(item.Key);
                    Destroy(item.Value.gameObject);
                    removed.Add(item.Key);
                }
            foreach (int id in removed)
            {
                ships.Remove(id);
                boundActors.Remove(id);
                combatAudioDrawSpawns.Remove(id);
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
            if (Freecam != null && Freecam.Active)
            {
                // Source camera stays in wire-space doubles; subtract the same origin as every actor.
                FlightCamera.transform.position = Relative(Freecam.Position);
                FlightCamera.transform.rotation = Rotation(Freecam.Rotation);
                FlightCamera.fieldOfView = BaseFov; // no boost FOV while in freecam
            }
            cockpitView.Draw(Cockpit && (Freecam == null || !Freecam.Active), FlightCamera,
                state.EngineOff, state.GearDown);
            combatView?.Draw(game, visualPosition, now, this);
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
            // Render only current admitted Hub facts. A null, malformed or wrong-scope
            // packet destroys owned VFX now; no inferred phase/age/direction or stale mesh.
            if (sectorName == "hub" && game.Playing && game.World.Ready
                && game.Session.Connected && game.Generation == game.Session.Generation
                && game.MatchMid >= 0 && WhalePresentation.TryRead(game.Whale, out var whale))
            {
                if (whaleView == null || whaleView.Id != whale.Id)
                {
                    whaleView?.Dispose();
                    whaleView = new WhaleView(root.transform, whale.Id);
                }
                // Browser frame() caps update(dt) to .05s and substitutes .016s for a zero frame.
                // This clock is whale-only; leave ship, remote and flight clocks untouched.
                whaleView.Draw(whale, game.Whale, this, now,
                    WhalePresentation.BrowserFrameSeconds(Time.unscaledDeltaTime));
            }
            else if (whaleView != null)
            {
                whaleView.Dispose();
                whaleView = null;
            }
        }

        static bool CombatAudioFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        // A beam event is received during Pump, before this frame's Draw. Browser uses
        // the ship position from the PREVIOUS render frame, not a new receipt-time pose.
        // Only expose last drawn, currently scoped/visible remote ships. No new sampling
        // of the incoming snapshot for the audible position; unknown means silence.
        public bool TryCombatAudioPreviousRemotePosition(Game game, int id, out Vector3 position)
        {
            position = default;
            if (!remoteFrameReady || !ReferenceEquals(trackedGame, game)
                || !game.Playing || !game.World.Ready || game.Generation != game.Session.Generation
                || remoteFrameGeneration != game.Generation || remoteFrameEpoch != game.WorldEpoch
                || remoteFrameMid != game.MatchMid || remoteFrameSpawn != game.Predictor.Spawn
                || !boundActors.TryGetValue(id, out var drawn)
                || !game.Ships.TryGetValue(id, out var current) || !ReferenceEquals(drawn, current)
                || !combatAudioDrawSpawns.TryGetValue(id, out int drawnSpawn)
                || drawnSpawn != current.ScopeSpawn || current.ScopeSpawn < 0
                || current.Id != id || current.ScopeGeneration != game.Generation
                || current.ScopeMid != game.MatchMid || current.ScopeWorldEpoch != game.WorldEpoch
                || current.Hidden || !current.SnapshotFlags.HasValue
                || (current.SnapshotFlags.Value & 1) == 0 || current.Samples.Count == 0
                || !ships.TryGetValue(id, out var transform) || !transform || !transform.gameObject.activeInHierarchy)
                return false;
            var latest = current.Samples[current.Samples.Count - 1];
            // A new spawn/death/hidden/incomplete snapshot makes the previous render
            // unknown. No RemoteMotionSampler.TrySample here: it allocates a pose.
            if (latest.ScopeSpawn != current.ScopeSpawn || !latest.Alive
                || !latest.ServerMilliseconds.HasValue || !latest.Velocity.HasValue
                || !CombatAudioFinite(latest.ServerMilliseconds.Value)
                || !CombatAudioFinite(latest.P.X) || !CombatAudioFinite(latest.P.Y) || !CombatAudioFinite(latest.P.Z)
                || !CombatAudioFinite(latest.Q.X) || !CombatAudioFinite(latest.Q.Y)
                || !CombatAudioFinite(latest.Q.Z) || !CombatAudioFinite(latest.Q.W)
                || !CombatAudioFinite(latest.Velocity.Value.X) || !CombatAudioFinite(latest.Velocity.Value.Y)
                || !CombatAudioFinite(latest.Velocity.Value.Z)) return false;
            position = transform.position; // already rebased by the last Draw
            return true;
        }

        // Only an authoritative actor's accepted livery ID is passed by Configure.
        // No local inventory/achievement or loadout mutation is inferred here.
        GameObject BuildActorHull(
            JObject loadout, int stage, Color teamColor, string livery, Transform parent
        )
        {
            var hull = OriginalArt.Ship(loadout, stage, parent, teamColor);
            try { shipLivery?.Apply(hull, loadout, livery); }
            catch { hull.SetActive(false); OwnedUnityResources.Release(hull); throw; }
            return hull;
        }

        // The same host-captured, unrounded pre-Pump clock used by actor meshes.
        // Recheck all scopes on GUI repaint; no receipt-time or new sampling clock.
        public bool TryHudFrame(Game game, out double seconds)
        {
            seconds = remoteFrameSeconds;
            return FlightCamera && remoteFrameReady && ReferenceEquals(trackedGame, game)
                && game != null && game.Playing && game.LocalAlive && game.World.Ready
                && game.Session.Connected && game.Generation == game.Session.Generation
                && remoteFrameGeneration == game.Generation
                && remoteFrameEpoch == game.WorldEpoch && remoteFrameMid == game.MatchMid
                && remoteFrameSpawn == game.Predictor.Spawn;
        }

        public const int ProjectedLabelsOwned = -2;

        public void Labels(Game game, int selectedProjectedLabelId = -1)
        {
            // Source drawHUD owns projected marks and labels when admitted. Native-only
            // labels would duplicate allied names and invent unselected enemy names.
            if (selectedProjectedLabelId == ProjectedLabelsOwned) return;
            if (!FlightCamera || !game.Playing || !remoteFrameReady
                || !ReferenceEquals(trackedGame, game)
                || remoteFrameGeneration != game.Generation || remoteFrameEpoch != game.WorldEpoch
                || remoteFrameMid != game.MatchMid || remoteFrameSpawn != game.Predictor.Spawn)
                return;
            var occupied = new List<Rect>();
            foreach (var pair in game.Ships)
            {
                if (pair.Key == game.You || pair.Key == selectedProjectedLabelId)
                    continue;
                if (!game.TryRemotePose(pair.Key, remoteFrameSeconds, out var s))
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
                GUI.color = SectorActorVisual.MarkerColor(
                    pair.Value.Npc,
                    SectorActorVisual.TeamColor(pair.Value.Team, game.Ships[game.You].Team)
                );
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
            sky?.Clear();

        }
    }
}
