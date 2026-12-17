using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;

namespace Qub3.UnityClient
{
    public sealed class WorldView : MonoBehaviour
    {
        GameObject tutorialRing;
        GameObject root,
            shipRoot;
        readonly List<int> removedShipIds = new List<int>();
        public Camera FlightCamera;
        // Bound by NativeApp. Presentation-only death camera, before all camera consumers.
        public NativeDeathSpectatorCamera DeathSpectator;
        public double DeathSceneSeconds, DeathFrameSeconds;
        public SourceFreecam Freecam { get; set; }

        public void BindCockpitScreen(string id, Texture texture) =>
            cockpitView.BindScreen(id, texture);

        CockpitView cockpitView;
        readonly Dictionary<int, Transform> ships = new Dictionary<int, Transform>();
        readonly Dictionary<int, RemoteShip> boundActors = new Dictionary<int, RemoteShip>();
        readonly Dictionary<int, int> combatAudioDrawSpawns = new Dictionary<int, int>();
        SectorSky sky;
        ArenaBeaconView beaconView;
        ArenaTurretView turretView;
        SectorClouds cloudView;
        SectorGateVisual gateView;
        SourceRaceView raceView;
        CombatView combatView;
        NativeLocalFirePresentation localFire = new NativeLocalFirePresentation();
        // NativeApp binds before Pump/Step, including the first admitted command.
        public void BindLocalFire(Game game) => localFire.Bind(game);
        public void SyncLocalFire(Game game, double now) => localFire.Sync(game, now);
        public void ShieldImpact(int id, V3 at, double now) => shipShield?.Impact(id, Relative(at), now);
        NativeDeathParticles deathParticles;
        NativeHubDockMechanic hubDockMechanic;
        NativeHubMegastructure hubMegastructure;
        NativeMegastructureArenaColosseum arenaMegastructure;
        GreenhouseView greenhouse;
        // Static art lives outside the per-snapshot root and is attached only while its
        // sector is active. Server-owned gates, clouds, ships and crops stay per-world.
        GameObject staticArtCacheRoot, cachedHubHolder, cachedGardenExteriorHolder, cachedGardenInteriorHolder;
        NativeHubMegastructure cachedHub;
        GreenhouseView cachedGardenExterior, cachedGardenInterior;
        public const int StaticArtPreloadTotal = 3;
        public int StaticArtPreloadCompleted => (cachedHub != null ? 1 : 0)
            + (cachedGardenExterior != null ? 1 : 0) + (cachedGardenInterior != null ? 1 : 0);
        public bool StaticArtPreloadReady => StaticArtPreloadCompleted == StaticArtPreloadTotal
            && StaticArtPreloadError == null;
        public string StaticArtPreloadError { get; private set; }
        NativeUtilityObjects utilityView;
        NativeSpawnProtection spawnShimmer;
        NativeStatusParticles statusParticles;
        // Status and utility low-rate policy follows the independently persisted effects quality.
        public bool SourceEffectsLowQuality;
        int worldEffectGeneration = -1, worldEffectMid = -1, worldEffectSpawn = -1;
        long worldEffectEpoch = -1;
        readonly Dictionary<int, UtilityObjectPresentation.Endpoint> utilityEndpoints =
            new Dictionary<int, UtilityObjectPresentation.Endpoint>();
        public SourceDeathParticlePolicy.Quality DeathEffectQuality = SourceDeathParticlePolicy.Quality.High;
        // A bounded Unity shadow-distance approximation of the source light-space radius.
        // The actual map refresh rate/caster budgets are not claimed equivalent.
        static readonly List<WorldView> shadowOwners = new List<WorldView>();
        static ShadowQuality originalShadows, appliedShadows;
        static float originalShadowDistance, appliedShadowDistance;
        static int originalShadowCascades, appliedShadowCascades;
        static ShadowProjection originalShadowProjection, appliedShadowProjection;
        static ShadowResolution originalShadowResolution, appliedShadowResolution;
        bool visualShadows = true, visualAtmosphereActive = true, visualAtmosphereFeature = true;
        NativeVisualQuality visualQuality = NativeVisualQuality.Ultra;
        SectorCloudAtmosphere optionalAtmosphere;
        public bool VisualShadows
        {
            get => visualShadows;
            set { visualShadows = value; ApplyShadowPolicy(); }
        }
        public NativeVisualQuality VisualQuality
        {
            get => visualQuality;
            set
            {
                visualQuality = value < NativeVisualQuality.Low || value > NativeVisualQuality.Cinematic
                    ? NativeVisualQuality.Ultra : value;
                // Current source22 effects consume the same persisted quality, never EnhancedGraphics.
                SourceEffectsLowQuality = visualQuality == NativeVisualQuality.Low;
                DeathEffectQuality = visualQuality == NativeVisualQuality.Low
                    ? SourceDeathParticlePolicy.Quality.Low : visualQuality == NativeVisualQuality.Medium
                    ? SourceDeathParticlePolicy.Quality.Medium : SourceDeathParticlePolicy.Quality.High;
                ApplyShadowPolicy();
                ApplyUltraFxGlobal();
                if (sectorView != null) sectorView.VisualQuality = visualQuality;
            }
        }
        public bool VisualAtmosphereActive
        {
            get => visualAtmosphereActive;
            set { visualAtmosphereActive = value; if (!value) optionalAtmosphere?.Sync(cloudView, false, false, 0); ApplyUltraFxGlobal(); }
        }
        public bool VisualAtmosphere
        {
            get => visualAtmosphereFeature;
            set { visualAtmosphereFeature = value; if (!value) optionalAtmosphere?.Sync(cloudView, false, false, 0); ApplyUltraFxGlobal(); }
        }

        void ApplyShadowPolicy()
        {
            if (!sky || disposed) return;
            sky.ConfigureFlightShadows(visualShadows, visualQuality);
            if (!shadowOwners.Contains(this))
            {
                if (shadowOwners.Count == 0)
                {
                    originalShadows = QualitySettings.shadows;
                    originalShadowDistance = QualitySettings.shadowDistance;
                    originalShadowCascades = QualitySettings.shadowCascades;
                    originalShadowProjection = QualitySettings.shadowProjection;
                    originalShadowResolution = QualitySettings.shadowResolution;
                }
                shadowOwners.Add(this);
            }
            if (shadowOwners[shadowOwners.Count - 1] != this) return;
            appliedShadows = visualShadows ? ShadowQuality.All : ShadowQuality.Disable;
            appliedShadowDistance = visualShadows
                ? (visualQuality == NativeVisualQuality.Low ? 96f
                    : visualQuality == NativeVisualQuality.Medium ? 144f
                    : visualQuality == NativeVisualQuality.High ? 192f
                    : visualQuality == NativeVisualQuality.Ultra ? 360f : 1200f)
                : 0f;
            appliedShadowCascades = visualShadows ? (visualQuality >= NativeVisualQuality.Ultra ? 4 : visualQuality == NativeVisualQuality.High ? 2 : 0) : 0;
            appliedShadowProjection = ShadowProjection.StableFit;
            appliedShadowResolution = visualQuality >= NativeVisualQuality.Ultra ? ShadowResolution.VeryHigh
                : visualQuality == NativeVisualQuality.High ? ShadowResolution.High : ShadowResolution.Medium;
            QualitySettings.shadows = appliedShadows;
            QualitySettings.shadowDistance = appliedShadowDistance;
            QualitySettings.shadowCascades = appliedShadowCascades;
            QualitySettings.shadowProjection = appliedShadowProjection;
            QualitySettings.shadowResolution = appliedShadowResolution;
        }

        void ReleaseShadowPolicy()
        {
            int index = shadowOwners.IndexOf(this);
            if (index < 0) return;
            bool wasTop = index == shadowOwners.Count - 1;
            shadowOwners.RemoveAt(index);
            if (!wasTop) return;
            // External changes while we owned the globals must never be overwritten.
            bool stillOwned = QualitySettings.shadows == appliedShadows
                && QualitySettings.shadowDistance == appliedShadowDistance
                && QualitySettings.shadowCascades == appliedShadowCascades
                && QualitySettings.shadowProjection == appliedShadowProjection
                && QualitySettings.shadowResolution == appliedShadowResolution;
            if (!stillOwned) return;
            if (shadowOwners.Count != 0) shadowOwners[shadowOwners.Count - 1].ApplyShadowPolicy();
            else
            {
                QualitySettings.shadows = originalShadows;
                QualitySettings.shadowDistance = originalShadowDistance;
                QualitySettings.shadowCascades = originalShadowCascades;
                QualitySettings.shadowProjection = originalShadowProjection;
                QualitySettings.shadowResolution = originalShadowResolution;
            }
        }

        readonly System.Random deathRandom = new System.Random();
        sealed class DrawnDeathSource
        {
            public RemoteShip Actor;
            public int Generation, Mid, Spawn;
            public long Epoch;
            public RemoteSample Pose;
            public string Geometry;
            public Color Color;
        }
        readonly Dictionary<int, DrawnDeathSource> drawnDeathSources =
            new Dictionary<int, DrawnDeathSource>();
        readonly Dictionary<SectorActorVisual, (GameObject model, bool shadowOnly)> localShadowStates =
            new Dictionary<SectorActorVisual, (GameObject, bool)>();
        readonly List<MeshRenderer> shadowOnlyRenderers = new List<MeshRenderer>();
        ShipFxView shipFx;
        ShipSurfaceView shipSurface;
        ShipShieldView shipShield;
        NativeUltraPost ultraPost;
        SelectiveBloomCandidate selectiveBloom;
        NativeDynamicLights dynamicLights;
        NativeSpaceDust spaceDust;
        NativeFlightRenderScale renderScaleHost;
        ShipLiveryView shipLivery;
        NativeFinishEnvironment finishEnvironment;
        NativeOriginalFinishSurface finishSurface;
        bool finishUnavailable;
        bool visualMaterials = true, visualDetail = true, visualCombat = true;
        // Browser: finishes require VIS.active && features.materials. Detail is its
        // own feature gate, not a quality preset or a substitute for Enhanced.
        public bool VisualMaterials
        {
            get => visualMaterials;
            set
            {
                if (visualMaterials == value) return;
                visualMaterials = value;
                if (!value) RetireFinishes();
            }
        }
        public bool VisualDetail
        {
            get => visualDetail;
            set { visualDetail = value; } // next accepted actor draw rebuilds private detail meshes
        }
        public bool VisualCombat
        {
            get => visualCombat;
            set
            {
                if (visualCombat == value) return;
                visualCombat = value;
                shipShield?.ModeChanged();
                ApplyUltraFxGlobal();
            }
        }
        void RetireFinishes()
        {
            // Cloak caches the preceding finished material. Uncloak first, then
            // restore the original mesh/material before disposing owned clones.
            foreach (int id in ships.Keys) shipSurface?.Hide(id);
            finishSurface?.Dispose(); finishSurface = null;
            finishEnvironment?.Dispose(); finishEnvironment = null;
        }
        void FinishFailed(Exception problem)
        {
            finishUnavailable = true; // optional rendering must not stop accepted ships
            Debug.LogWarning("Enhanced finishes unavailable: " + problem.Message);
            RetireFinishes();
        }
        void SyncFinishEnvironment(string sector)
        {
            if (!enhancedGraphics || finishUnavailable) return;
            try
            {
                if (finishEnvironment == null) finishEnvironment = new NativeFinishEnvironment();
                finishEnvironment.Select(sector);
            }
            catch (Exception problem) { FinishFailed(problem); }
        }
        void DrawFinish(int id, SectorActorVisual actor, JObject loadout, int stage,
            bool cloaked, string sector)
        {
            if (!enhancedGraphics || !visualMaterials || finishUnavailable)
            {
                shipSurface?.Hide(id);
                finishSurface?.Retire(id);
                return;
            }
            if (cloaked) return; // cloak owns the renderer until its own Hide restores it
            shipSurface?.Hide(id);
            try
            {
                if (finishEnvironment == null) finishEnvironment = new NativeFinishEnvironment();
                if (!finishEnvironment.Select(sector)) return;
                if (finishSurface == null) finishSurface = new NativeOriginalFinishSurface(finishEnvironment);
                finishSurface.UpdateEnvironment();
                // Livery or unsupported capital art stays on original material.
                finishSurface.Apply(id, actor.Model, loadout, stage, true, visualDetail);
            }
            catch (Exception problem) { FinishFailed(problem); }
        }
        bool enhancedGraphics = true;
        bool visualBloom = true;
        bool visualSsr = true, visualSsao = true, visualGodRays = true, visualLensFx = true;
        public bool VisualSsr { get => visualSsr; set { if (visualSsr == value) return; visualSsr = value; ApplyUltraFxGlobal(); } }
        public bool VisualSsao { get => visualSsao; set { if (visualSsao == value) return; visualSsao = value; ApplyUltraFxGlobal(); } }
        public bool VisualGodRays { get => visualGodRays; set { if (visualGodRays == value) return; visualGodRays = value; ApplyUltraFxGlobal(); } }
        public bool VisualLensFx { get => visualLensFx; set { if (visualLensFx == value) return; visualLensFx = value; ApplyUltraFxGlobal(); } }
        // Browser VIS.features.bloom is independent of VIS.active: turning off
        // only this finish must not disable enhanced ship materials or shields.
        public void RegisterGlowTree(GameObject ownedRoot)
        {
            if (enhancedGraphics && selectiveBloom) selectiveBloom.RegisterOriginalGlowTree(ownedRoot);
        }

        public void UnregisterGlowTree(GameObject ownedRoot)
        {
            selectiveBloom?.UnregisterOriginalGlowTree(ownedRoot);
        }

        public bool VisualBloom
        {
            get => visualBloom;
            set
            {
                if (visualBloom == value) return;
                visualBloom = value;
                if (selectiveBloom) selectiveBloom.BloomFeature = value;
                ApplyUltraFxGlobal();
            }
        }
        void ApplyUltraFxGlobal()
        {
            Shader.SetGlobalFloat("_Qub3UltraFx",
                enhancedGraphics
                    ? (visualQuality >= NativeVisualQuality.Ultra ? 1f : visualQuality == NativeVisualQuality.High ? 0.5f : 0f)
                    : 0f);
            int q = (int)visualQuality;
            if (ultraPost)
            {
                ultraPost.EnhancedGraphics = enhancedGraphics;
                ultraPost.BloomFeature = visualBloom;
                ultraPost.QualityLevel = q;
                ultraPost.VisualSsr = visualSsr;
                ultraPost.VisualSsao = visualSsao;
                ultraPost.VisualGodRays = visualGodRays;
                ultraPost.VisualLensFx = visualLensFx;
            }
            dynamicLights?.Configure(enhancedGraphics, q, visualCombat);
            spaceDust?.Configure(enhancedGraphics, q, visualAtmosphereActive && visualAtmosphereFeature, reducedMotion);
        }

        public bool EnhancedGraphics
        {
            get => enhancedGraphics;
            set
            {
                if (enhancedGraphics == value) return;
                enhancedGraphics = value;
                if (!value) RetireFinishes();
                shipShield?.ModeChanged(); // source setVisualMode resets every hit/lastShield
                if (selectiveBloom)
                {
                    selectiveBloom.EnhancedGraphics = value;
                    if (!value) selectiveBloom.ClearSources();
                }
                ApplyUltraFxGlobal();
            }
        }
        Game trackedGame;
        readonly DamageCameraShake damageShake = new DamageCameraShake();
        Vector3 lastDamageOffset;
        NativeApp damageShakeHost;
        bool reducedMotion;
        // NativeSettingsPanel applies the native-only reduced accepted-damage motion preference.
        public bool ReducedMotion
        {
            get => reducedMotion;
            set { if (reducedMotion == value) return; reducedMotion = value; ApplyUltraFxGlobal(); }
        }
        double remoteFrameSeconds;
        int remoteFrameGeneration, remoteFrameMid, remoteFrameSpawn;
        long remoteFrameEpoch;
        bool remoteFrameReady;
        readonly Dictionary<Transform, V3> fixedBodies = new Dictionary<Transform, V3>();
        // SOURCE41-OWN-SKILL-STATE-BEGIN
        World skillSceneWorld;
        Game.OwnSkillVisualWitness ownSkillVisual,ownSkillResourceScope;
        long ownSkillDrawOrdinal,ownSkillConsumedOrdinal;
        NativeSkillBursts ownSkillBursts;
        NativeSkillAudio ownSkillAudio;
        GameObject ownSkillAudioRoot;
        readonly System.Random ownSkillRandom=new System.Random();
        // SOURCE41-OWN-SKILL-STATE-END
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
        bool cockpitPreference;
        // _client.js repairCameraOn: while docked with the mechanic out, the camera follows the robot
        // and the cockpit is suppressed; the saved preference returns on undock.
        public bool RepairCamera { get; private set; }
        public bool CockpitPreference => cockpitPreference;
        public bool Cockpit
        {
            get => cockpitPreference && !RepairCamera;
            set => cockpitPreference = value;
        }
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
            damageShakeHost = GetComponent<NativeApp>();
            var camera = new GameObject("QUB3 flight camera");
            FlightCamera = camera.AddComponent<Camera>();
            FlightCamera.nearClipPlane = .5f;
            FlightCamera.farClipPlane = 12000;
            FlightCamera.fieldOfView = 70;
            FlightCamera.clearFlags = CameraClearFlags.Skybox;
            FlightCamera.cullingMask &= ~((1 << 26) | (1 << 27) | (1 << 28) | (1 << 29)); // Finish / livery / collection / cockpit RT layers.
            camera.AddComponent<AudioListener>();
            cockpitView = camera.AddComponent<CockpitView>();
            // The sky helper owns its unique material, sun and globals; shadows policy stays here.
            QualitySettings.pixelLightCount = Math.Max(1, QualitySettings.pixelLightCount);
            // Capture and own only the independently controlled shadow globals below.
            FlightCamera.renderingPath = RenderingPath.Forward;
            ultraPost = camera.AddComponent<NativeUltraPost>();
            selectiveBloom = camera.AddComponent<SelectiveBloomCandidate>();
            selectiveBloom.EnhancedGraphics = enhancedGraphics;
            selectiveBloom.BloomFeature = visualBloom;
            dynamicLights = gameObject.AddComponent<NativeDynamicLights>();
            spaceDust = gameObject.AddComponent<NativeSpaceDust>();
            sky = gameObject.AddComponent<SectorSky>();
            sky.Build("hub");
            ApplyShadowPolicy();
            ApplyUltraFxGlobal();

        }

#if UNITY_EDITOR
        // Ordinary MonoBehaviours need not receive Awake/OnDestroy in Edit mode.
        // Exercise the same runtime paths without enabling ExecuteAlways on game rendering.
        public void InitializeForEditorChecks() => Awake();

        public void DisposeForEditorChecks() => OnDestroy();
#endif

        public void WarmStaticArtStep()
        {
            if (disposed || StaticArtPreloadReady || StaticArtPreloadError != null) return;
            try
            {
                if (cachedHub == null) EnsureHubArt();
                else if (cachedGardenExterior == null) EnsureGardenExterior();
                else EnsureGardenInterior();
            }
            catch (Exception error)
            {
                // Loading displays the failure. Never retry a partial construction each frame.
                if (StaticArtPreloadError == null)
                    StaticArtPreloadError = "Static sector art: " + error.Message;
                Debug.LogError("Static sector art preload failed: " + error);
            }
        }

        void EnsureStaticArtCacheRoot()
        {
            if (staticArtCacheRoot) return;
            staticArtCacheRoot = new GameObject("QUB3 preloaded Hub and greenhouse art");
            try { staticArtCacheRoot.SetActive(false); }
            catch
            {
                OwnedUnityResources.Release(staticArtCacheRoot);
                staticArtCacheRoot = null;
                throw;
            }
        }

        void RecordStaticArtWarm(string name, System.Diagnostics.Stopwatch clock, long beforeBytes)
        {
            clock.Stop();
            long afterBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            Debug.Log("Preloaded " + name + " in " + clock.Elapsed.TotalMilliseconds.ToString("F1")
                + " ms; approximate Unity allocated delta "
                + ((afterBytes - beforeBytes) / (1024.0 * 1024.0)).ToString("F1") + " MiB");
        }

        void EnsureHubArt()
        {
            if (cachedHub != null) return;
            EnsureStaticArtCacheRoot();
            long beforeBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var holder = new GameObject("Preloaded Hub structure");
            holder.transform.SetParent(staticArtCacheRoot.transform, false);
            NativeHubMegastructure art = null;
            try
            {
                art = new NativeHubMegastructure(holder.transform);
                RecordStaticArtWarm("Hub structure", clock, beforeBytes);
                cachedHubHolder = holder;
                cachedHub = art;
            }
            catch (Exception error)
            {
                art?.Dispose();
                RetireFailedStaticArt(holder);
                StaticArtPreloadError = "Hub structure: " + error.Message;
                throw;
            }
        }

        void EnsureGardenExterior()
        {
            if (cachedGardenExterior != null) return;
            EnsureStaticArtCacheRoot();
            long beforeBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var holder = new GameObject("Preloaded greenhouse exterior");
            holder.transform.SetParent(staticArtCacheRoot.transform, false);
            GreenhouseView art = null;
            try
            {
                art = new GreenhouseView(holder.transform);
                art.Exterior();
                RecordStaticArtWarm("greenhouse exterior", clock, beforeBytes);
                cachedGardenExteriorHolder = holder;
                cachedGardenExterior = art;
            }
            catch (Exception error)
            {
                art?.Dispose();
                RetireFailedStaticArt(holder);
                StaticArtPreloadError = "Greenhouse exterior: " + error.Message;
                throw;
            }
        }

        void EnsureGardenInterior()
        {
            if (cachedGardenInterior != null) return;
            EnsureStaticArtCacheRoot();
            long beforeBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var holder = new GameObject("Preloaded greenhouse interior");
            holder.transform.SetParent(staticArtCacheRoot.transform, false);
            GreenhouseView art = null;
            try
            {
                art = new GreenhouseView(holder.transform);
                art.Interior(null); // The live exit gate marker is attached on entry.
                RecordStaticArtWarm("greenhouse interior", clock, beforeBytes);
                cachedGardenInteriorHolder = holder;
                cachedGardenInterior = art;
            }
            catch (Exception error)
            {
                art?.Dispose();
                RetireFailedStaticArt(holder);
                StaticArtPreloadError = "Greenhouse interior: " + error.Message;
                throw;
            }
        }

        void AttachCachedArt(GameObject holder)
        {
            holder.transform.SetParent(root.transform, false);
            holder.transform.localPosition = Vector3.zero;
            holder.transform.localRotation = Quaternion.identity;
            holder.SetActive(true);
        }

        void DetachCachedArt(GameObject holder)
        {
            if (!holder || !staticArtCacheRoot) return;
            holder.SetActive(false);
            holder.transform.SetParent(staticArtCacheRoot.transform, false);
        }

        static void ReleaseCachedMeshes(GameObject holder)
        {
            if (!holder) return;
            foreach (var owner in holder.GetComponentsInChildren<OwnedUnityResources>(true))
                owner.ReleaseMeshes();
        }

        void RetireFailedStaticArt(GameObject holder)
        {
            if (holder)
            {
                holder.SetActive(false);
                holder.transform.SetParent(null, false);
                ReleaseCachedMeshes(holder);
                OwnedUnityResources.Release(holder);
            }
            if (staticArtCacheRoot && staticArtCacheRoot.transform.childCount == 0)
            {
                OwnedUnityResources.Release(staticArtCacheRoot);
                staticArtCacheRoot = null;
            }
        }

        void DisposeStaticArtCache()
        {
            cachedHub?.Dispose();
            cachedGardenExterior?.Dispose();
            cachedGardenInterior?.Dispose();
            cachedHub = null;
            cachedGardenExterior = cachedGardenInterior = null;
            ReleaseCachedMeshes(staticArtCacheRoot);
            OwnedUnityResources.Release(staticArtCacheRoot);
            staticArtCacheRoot = cachedHubHolder = cachedGardenExteriorHolder = cachedGardenInteriorHolder = null;
        }

        public void Clear()
        {
            RetireDamageShake();
            RetireOwnSkillFeedback(); skillSceneWorld=null;
            if (selectiveBloom) selectiveBloom.ClearSources();
            dynamicLights?.Clear();
            spaceDust?.Clear();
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
                trackedGame.DeathBurstAccepted -= OnDeathBurstAccepted;
                trackedGame = null;
            }
            optionalAtmosphere?.Clear(); // Return original GLOW before owned cloud release.
            optionalAtmosphere = null;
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
            turretView?.Dispose();
            turretView = null;
            localFire.Clear();
            combatView?.Dispose();
            combatView = null;
            deathParticles?.Dispose();
            deathParticles = null;
            hubDockMechanic?.Dispose();
            hubDockMechanic = null;
            if (hubMegastructure != null)
            {
                if (ReferenceEquals(hubMegastructure, cachedHub)) DetachCachedArt(cachedHubHolder);
                else hubMegastructure.Dispose();
            }
            hubMegastructure = null;
            arenaMegastructure?.Dispose();
            arenaMegastructure = null;
            if (greenhouse != null)
            {
                if (ReferenceEquals(greenhouse, cachedGardenExterior))
                {
                    DetachCachedArt(cachedGardenExteriorHolder);
                    greenhouse.Root.localPosition = Vector3.zero;
                    greenhouse.Root.localRotation = Quaternion.Euler(0, 180, 0);
                }
                else if (ReferenceEquals(greenhouse, cachedGardenInterior))
                {
                    DetachCachedArt(cachedGardenInteriorHolder);
                    greenhouse.ClearLiveState();
                    greenhouse.Root.localPosition = Vector3.zero;
                }
                else greenhouse.Dispose();
            }
            greenhouse = null;
            RepairCamera = false;
            utilityView?.Dispose(); utilityView = null;
            spawnShimmer?.Dispose(); spawnShimmer = null;
            statusParticles?.Dispose(); statusParticles = null;
            utilityEndpoints.Clear();
            worldEffectGeneration = worldEffectMid = worldEffectSpawn = -1; worldEffectEpoch = -1;
            shipShield?.Dispose();
            shipShield = null;
            shipSurface?.Dispose();
            shipSurface = null;
            finishSurface?.Dispose(); finishSurface = null;
            finishEnvironment?.Dispose(); finishEnvironment = null;
            finishUnavailable = false;
            shipFx?.Dispose();
            shipFx = null;
            if (shipRoot) shipRoot.SetActive(false); // old FX teardown precedes root removal
            shipLivery?.Dispose(); // hide material owners before releasing sector livery clones
            shipLivery = null;
            fixedBodies.Clear();
            tutorialRing = null;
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
            root = shipRoot = null;
            ships.Clear();
            boundActors.Clear();
            localShadowStates.Clear();
            hullMounts.Clear(); // parts are children of the released ship models
            drawnDeathSources.Clear();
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
            skillSceneWorld=world;
            try
            {
                sectorName = string.IsNullOrEmpty(world.Sector) ? "hub" : world.Sector;
                bool arena = world.CompetitiveArena && CompetitiveMatchState.Arena(sectorName);
                bool lesson = world.AllowTutorial && sectorName == "tut";
                bool garden = sectorName == "greenhouse";
                if (!arena && !lesson && !garden && sectorName != "hub" && sectorName != "quarry" && sectorName != "haven" && sectorName != "abyss"
                    && sectorName != "drift" && sectorName != "foundry" && sectorName != "reach"
                    && sectorName != "rim" && sectorName != "crucible" && sectorName != "strike" && sectorName != "gravlab")
                    throw new InvalidOperationException("Unrecognized authoritative world sector");
                root = new GameObject("Original " + sectorName + " art");
                shipRoot = new GameObject("Replicated voxel ships");
                if (sectorName == "hub")
                {
                    EnsureHubArt();
                    AttachCachedArt(cachedHubHolder);
                    hubMegastructure = cachedHub;
                    hubMotion = Array.Empty<Transform>();
                    hubDockMechanic = new NativeHubDockMechanic(root.transform);
                }
                else
                    hubMotion = Array.Empty<Transform>();
                turretView = new ArenaTurretView(root.transform); // turrets deploy in sectors as well as arenas
                if (arena)
                {
                    if (sectorName == "dom") beaconView = new ArenaBeaconView(root.transform);
                    var ring = ArenaRingVisual.Build(root.transform);
                    fixedBodies.Add(ring.transform, new V3());
                    var colosseumAnchor = new GameObject("ArenaColosseumAnchor");
                    colosseumAnchor.transform.SetParent(root.transform, false);
                    fixedBodies.Add(colosseumAnchor.transform, new V3());
                    arenaMegastructure = new NativeMegastructureArenaColosseum(colosseumAnchor.transform);
                }
                // Browser sectorLook(null): Hub panorama and stars, warm arena lighting.
                if (arena) sky.SetArena();
                else sky.SetSector(sectorName);
                if (lesson)
                {
                    tutorialRing = BuildLessonRing(root.transform);
                    tutorialRing.SetActive(false);
                }
                foreach (var body in world.Bodies)
                {
                    if (body.Kind != "voxels" || body.SourceKind == "asteroid")
                        continue;
                    var cells = new List<OriginalArt.Cell>();
                    bool meridian = sectorName == "gravlab" && body.SourceKind == "hulk";
                    var pal = new[]
                    {
                        meridian ? new Color(.65f, .72f, .78f) : new Color(.42f, .45f, .5f),
                        meridian ? new Color(.10f, .15f, .23f) : new Color(.2f, .22f, .26f),
                        meridian ? new Color(.30f, .95f, 1f) : new Color(1, .82f, .45f),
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
                        meridian ? "Meridian · derelict carrier" : "Original derelict " + body.Id,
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
                if (sectorName != "hub" && sectorName != "crucible" && !garden && !arena && !lesson)
                {
                    sectorView = new SectorView(world, root, sectorName);
                    sectorView.VisualQuality = visualQuality;
                }
                raceView = new SourceRaceView(world.RaceCourse, transform, Relative);
                gateView = SectorGateVisual.Build(transform, world.Gates,
                    new V3(OriginX, OriginY, OriginZ));
                if (garden)
                {
                    EnsureGardenInterior();
                    AttachCachedArt(cachedGardenInteriorHolder);
                    greenhouse = cachedGardenInterior;
                    fixedBodies.Add(greenhouse.Root, new V3());
                    greenhouse.SetExitGate(world.Gates);
                }
                else if (sectorName == "hub" && GreenhouseView.Gate(world.Gates, "greenhouse") is V3 entrance)
                {
                    // The Hub root already follows the floating origin. Frame the real ring only.
                    EnsureGardenExterior();
                    AttachCachedArt(cachedGardenExteriorHolder);
                    greenhouse = cachedGardenExterior;
                    greenhouse.Root.localPosition = Position(world.GatePosition("greenhouse", entrance));
                    MoveGreenhouse(world);
                }
                JArray exportedClouds;
                if (arena || lesson)
                {
                    if (world.Clouds == null || world.Clouds.Count != 0 || world.Gates == null || world.Gates.Count != 0
                        || (lesson && world.Bodies.Count != 0))
                        throw new InvalidOperationException("Arena has no sector clouds or gates");
                    exportedClouds = new JArray();
                }
                else
                {
                    var catalog = CurrentSectorResources.LoadCatalog();
                    exportedClouds = CurrentSectorResources.LoadClouds(catalog, sectorName);
                    ValidateClouds(world.Clouds, exportedClouds, sectorName);
                }
                cloudView = new SectorClouds();
                cloudView.Build(transform, exportedClouds, OriginX, OriginY, OriginZ);
                optionalAtmosphere = new SectorCloudAtmosphere();
                FlightCamera.clearFlags = CameraClearFlags.Skybox;
                combatView = new CombatView();
                // Optional rendering must not prevent an otherwise admitted world
                // when an older graphics driver lacks one effect shader.
                try { deathParticles = new NativeDeathParticles(); }
                catch (Exception error) { Debug.LogWarning("Death effects unavailable: " + error.Message); }
                try { utilityView = new NativeUtilityObjects(); }
                catch (Exception error) { Debug.LogWarning("Utility effects unavailable: " + error.Message); }
                try { spawnShimmer = new NativeSpawnProtection(); }
                catch (Exception error) { Debug.LogWarning("Protection effects unavailable: " + error.Message); }
                try { statusParticles = new NativeStatusParticles(); }
                catch (Exception error) { Debug.LogWarning("Status effects unavailable: " + error.Message); }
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

        // Source TorusGeometry(18,1.4,8,48), visual only; Node keeps all world authority.
        static GameObject BuildLessonRing(Transform parent)
        {
            const int around = 48, tube = 8;
            var vertices = new Vector3[(around + 1) * (tube + 1)];
            var colors = new Color[vertices.Length];
            var triangles = new int[around * tube * 6];
            for (int i = 0; i <= around; i++)
            for (int j = 0; j <= tube; j++)
            {
                float a = i * Mathf.PI * 2 / around, b = j * Mathf.PI * 2 / tube;
                int v = i * (tube + 1) + j;
                vertices[v] = new Vector3((18 + 1.4f * Mathf.Cos(b)) * Mathf.Cos(a),
                    (18 + 1.4f * Mathf.Cos(b)) * Mathf.Sin(a), 1.4f * Mathf.Sin(b));
                colors[v] = new Color(.243f, .91f, .824f);
                if (i == around || j == tube) continue;
                int k = (i * tube + j) * 6, n = v + tube + 1;
                triangles[k] = v; triangles[k + 1] = n; triangles[k + 2] = v + 1;
                triangles[k + 3] = v + 1; triangles[k + 4] = n; triangles[k + 5] = n + 1;
            }
            var obj = new GameObject("Original safe-flight course ring");
            obj.transform.SetParent(parent, false);
            var mesh = new Mesh { name = "Safe flight course torus" };
            mesh.vertices = vertices; mesh.colors = colors; mesh.triangles = triangles;
            mesh.RecalculateNormals();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = OriginalArt.Glow;
            obj.AddComponent<OwnedUnityResources>().CaptureMeshes();
            return obj;
        }

        public void TutorialMarker(NativeTutorialLesson lesson)
        {
            if (!tutorialRing || sectorName != "tut") return;
            tutorialRing.SetActive(lesson != null && lesson.Step == 0);
            if (lesson != null && lesson.Step == 0)
            {
                tutorialRing.transform.position = Relative(lesson.Marker);
                if (FlightCamera) tutorialRing.transform.LookAt(FlightCamera.transform.position);
            }
        }

        static void ValidateClouds(JArray actual, JArray source, string sector) =>
            CurrentSectorResources.ValidateClouds(CurrentSectorResources.LoadCatalog(), sector, actual, source);

        void OnVoxelChanged(int fieldId, int cellIndex, bool removed) =>
            sectorView?.VoxelChanged(fieldId);

        void OnDeathBurstAccepted(RemoteShip ship, RemoteSample pose)
        {
            var game = trackedGame;
            if (deathParticles == null || game == null || !game.Playing || !game.World.Ready
                || !game.Session.Connected || game.Generation != game.Session.Generation
                || game.MatchMid < 0 || !game.Ships.TryGetValue(ship.Id, out var current)
                || !ReferenceEquals(current, ship) || ship.Hidden || !pose.Velocity.HasValue
                || !drawnDeathSources.TryGetValue(ship.Id, out var drawn)
                || !ReferenceEquals(drawn.Actor, ship) || drawn.Spawn != ship.ScopeSpawn
                || drawn.Generation != game.Generation || drawn.Epoch != game.WorldEpoch
                || drawn.Mid != game.MatchMid || !drawn.Pose.Velocity.HasValue
                || pose.ScopeSpawn != ship.ScopeSpawn || ship.ScopeGeneration != game.Generation
                || ship.ScopeWorldEpoch != game.WorldEpoch || ship.ScopeMid != game.MatchMid
                || !ships.TryGetValue(ship.Id, out var visualTransform)
                || !boundActors.TryGetValue(ship.Id, out var bound) || !ReferenceEquals(bound, ship)) return;
            var visual = visualTransform.GetComponent<SectorActorVisual>();
            if (!visual || !visual.Model) return; // no exact previous visible hull = no guessed debris
            bool capital = visual.Capital;
            // The original receive callback reads the prior displayed interpolation and
            // constructed hull, not a newer coalesced network sample/loadout or dead HP.
            JArray geometry = capital ? null : JArray.Parse(drawn.Geometry);
            var loadout = capital ? ship.Loadout : JObject.Parse((string)geometry[1]);
            int stage = capital ? 0 : (int)geometry[2];
            var voxels = NativeDeathParticles.Snapshot(loadout, stage, drawn.Color, capital);
            double radius = capital ? 190 : (double)OriginalArt.Catalog["hulls"][(string)loadout["hull"]]["r"];
            double scale = capital ? 1 : (double)OriginalArt.Catalog["hulls"][(string)loadout["hull"]]["size"];
            deathParticles.Bind(game.Generation, game.WorldEpoch, game.MatchMid);
            deathParticles.Accept(new SourceDeathParticlePolicy.Death(
                game.Generation, game.WorldEpoch, game.MatchMid, ship.ScopeSpawn,
                ship.Id, ship, drawn.Pose.P, drawn.Pose.Q, drawn.Pose.Velocity.Value,
                scale, radius, true, false), voxels, DeathEffectQuality, deathRandom.NextDouble);
        }

        void MoveGreenhouse(World world)
        {
            if (!world.HasGateOrbit || greenhouse == null || !ReferenceEquals(greenhouse, cachedGardenExterior)) return;
            gateView?.MoveGreenhouse(world, new V3(OriginX, OriginY, OriginZ));
            // Cached Hub art and the ring have different parent origins but one wire pose.
            greenhouse.MoveExterior(world);
        }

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
            // `now` is the same unrounded pre-Pump presentation clock used by the
            // accepted actor draw; browser VIS_TIME.value=G.t||0 has a different epoch.
            optionalAtmosphere?.Sync(cloudView, visualAtmosphereActive,
                visualAtmosphereFeature, now);
            deathParticles?.Bind(game.Generation, game.WorldEpoch, game.MatchMid);
            if (trackedGame != game)
            {
                RetireDamageShake();
                if (trackedGame != null)
                {
                    trackedGame.VoxelChanged -= OnVoxelChanged;
                    trackedGame.DeathBurstAccepted -= OnDeathBurstAccepted;
                }
                trackedGame = game;
                if (trackedGame != null)
                {
                    trackedGame.VoxelChanged += OnVoxelChanged;
                    trackedGame.DeathBurstAccepted += OnDeathBurstAccepted;
                }
            }
            // Wire simulation remains double precision. Only presentation is rebased, and every draw uses the same origin.
            var p = state.Position;
            if ((p - new V3(OriginX, OriginY, OriginZ)).Length > 4000)
            {
                var oldOrigin = new V3(OriginX, OriginY, OriginZ);
                OriginX = p.X;
                OriginY = p.Y;
                OriginZ = p.Z;
                var origin = new V3(OriginX, OriginY, OriginZ);
                var rebaseShift = Position(oldOrigin - origin);
                // Hub station/motion are at source origin; non-Hub roots remain identity.
                root.transform.position = sectorName == "hub" ? Relative(new V3()) : Vector3.zero;
                foreach (var fixedBody in fixedBodies)
                    if (fixedBody.Key) fixedBody.Key.position = Relative(fixedBody.Value);
                sectorView?.Rebase(origin);
                gateView?.Rebase(origin);
                raceView?.Rebase(Relative);
                cloudView?.Rebase(OriginX, OriginY, OriginZ);
                shipFx?.Rebase();
                combatView?.Rebase(rebaseShift);
                dynamicLights?.Rebase(rebaseShift);
            }
            game.World.AdvanceGateOrbit(now);
            MoveGreenhouse(game.World);
            Vector3 local = Relative(visualPosition);
            sectorView?.Tick(p);
            greenhouse?.Sync(game.BioState);
            if (game.RaceSupported && ReferenceEquals(game.World.RaceCourse, game.Race.Track))
                raceView?.Tick(game.Race, now);
            // Camera priority is resolved before all camera-dependent beacon, turret,
            // actor/shield and post-FX draws.
            var rotation = Rotation(state.Rotation);
            // Docking no longer hijacks the camera onto the repair mechanic; NativeApp enters
            // ship-orbit freecam instead while the cosmetic mechanic continues to tick below.
            RepairCamera = false;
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
            // This seam MUST precede cockpit, camera-dependent FX. Source spectator poses remain server-space doubles
            // until the same floating-origin transform as all world actors.
            if (DeathSpectator != null)
            {
                try
                {
                    if (game.LocalAlive)
                        DeathSpectator.ObserveAlive(this, !(Freecam?.Active ?? false));
                    else if (!(Freecam?.Active ?? false))
                    {
                        var spectatorCameraPosition = FlightCamera.transform.position;
                        var wire = new V3(OriginX + spectatorCameraPosition.x,
                            OriginY + spectatorCameraPosition.y, OriginZ - spectatorCameraPosition.z);
                        var frame = DeathSpectator.Sample(game, now, DeathFrameSeconds, DeathSceneSeconds, wire);
                        DeathSpectator.Draw(this, frame, false);
                    }
                }
                catch (Exception) { DeathSpectator.Retire(); /* Optional camera cannot invalidate the world. */ }
            }
            beaconView?.Tick(game, Position(new V3(OriginX, OriginY, OriginZ)), FlightCamera, Time.unscaledDeltaTime);
            turretView?.Tick(game, this);
            // Browser RAF dt, distinct from remote extrapolation and host fixed-step input.
            double shipFxFrameSeconds = ShipFxRules.BrowserFrameSeconds(Time.unscaledDeltaTime);
            shipFx?.BeginFrame(shipFxFrameSeconds);
            bool worldEffectsCurrent = game.WorldPresentationCurrent;
            if (!worldEffectsCurrent || worldEffectGeneration != game.Generation
                || worldEffectEpoch != game.WorldEpoch || worldEffectMid != game.MatchMid
                || worldEffectSpawn != game.Predictor.Spawn)
            {
                utilityView?.Clear(); spawnShimmer?.Clear(); statusParticles?.Clear();
                worldEffectGeneration = game.Generation; worldEffectEpoch = game.WorldEpoch;
                worldEffectMid = game.MatchMid; worldEffectSpawn = game.Predictor.Spawn;
            }
            utilityEndpoints.Clear();
            var objectScope = new UtilityObjectPresentation.Scope(game.Generation, game.WorldEpoch, game.MatchMid);
            bool statusFrame = worldEffectsCurrent && shipFxFrameSeconds > 0;
            if (statusFrame) statusParticles?.BeginFrame(shipFxFrameSeconds);
            game.AdvanceWorldPresentation(shipFxFrameSeconds);
            SyncFinishEnvironment(game.Sector);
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
                    drawnDeathSources.Remove(pair.Key);
                    statusParticles?.Hide(pair.Key); spawnShimmer?.Hide(pair.Key);
                    shipFx?.Hide(pair.Key);
                    shipSurface?.Hide(pair.Key);
                    finishSurface?.Retire(pair.Key);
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
                    selectiveBloom?.UnregisterOriginalGlowTree(oldTransform.gameObject);
                    var oldVisual = oldTransform.GetComponent<SectorActorVisual>();
                    if (oldVisual) localShadowStates.Remove(oldVisual);
                    oldTransform.gameObject.SetActive(false);
                    Destroy(oldTransform.gameObject);
                    if (boundActors.TryGetValue(pair.Key, out var retiredActor))
                        deathParticles?.Policy.ForgetActor(pair.Key, retiredActor);
                    statusParticles?.Hide(pair.Key); spawnShimmer?.Remove(pair.Key);
                    ships.Remove(pair.Key);
                    boundActors.Remove(pair.Key);
                    drawnDeathSources.Remove(pair.Key);
                    shipFx?.Hide(pair.Key);
                    shipSurface?.Hide(pair.Key);
                    finishSurface?.Retire(pair.Key);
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
                var previousModel = actor.Model;
                actor.Configure(
                    info.Npc, info.Name, info.Loadout, stage, teamColor, info.Livery, BuildActorHull
                );
                if (previousModel && previousModel != actor.Model)
                {
                    // Configure hides the old model; Unity Destroy is deferred.
                    // Restore cloak before releasing its cached finished material.
                    shipSurface?.Hide(pair.Key);
                    finishSurface?.Retire(pair.Key);
                    selectiveBloom?.UnregisterOriginalGlowTree(previousModel);
                }
                var gear = actor.Gear;
                if (gear)
                    gear.Show(
                        pair.Key == game.You ? state.GearDown : (info.SnapshotFlags.Value & 8192) != 0,
                        (float)shipFxFrameSeconds
                    );
                bool localBodyVisible = game.LocalAlive && (!Cockpit || (Freecam?.Active ?? false));
                bool localShadowOnly = isLocal && game.LocalAlive && Cockpit && !(Freecam?.Active ?? false) && enhancedGraphics && visualShadows;
                if (pair.Key == game.You)
                {
                    t.gameObject.SetActive(localBodyVisible || localShadowOnly);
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
                actor.PresentPilot(isLocal ? game.Station.PilotLook : info.PilotLook,
                    !ReducedMotion && worldEffectsCurrent && (!isLocal || localBodyVisible), (float)shipFxFrameSeconds);
                // Freeze only a genuine current live draw; later snapshot mutation must
                // not change this prior-frame same-life visual source before e:k arrives.
                if (info.ScopeSpawn >= 0 && !info.Hidden && actor.Model
                    && (isLocal ? game.LocalAlive : pose.Alive && pose.Velocity.HasValue))
                {
                    if (!drawnDeathSources.TryGetValue(pair.Key, out var drawn)
                        || !ReferenceEquals(drawn.Actor, info))
                    {
                        drawn = new DrawnDeathSource { Actor = info, Pose = new RemoteSample() };
                        drawnDeathSources[pair.Key] = drawn;
                    }
                    drawn.Generation = game.Generation; drawn.Epoch = game.WorldEpoch;
                    drawn.Mid = game.MatchMid; drawn.Spawn = info.ScopeSpawn;
                    drawn.Geometry = actor.GeometryKey; drawn.Color = teamColor;
                    drawn.Pose.P = isLocal ? state.Position : pose.P;
                    drawn.Pose.Q = isLocal ? state.Rotation : pose.Q;
                    drawn.Pose.Velocity = isLocal ? state.Velocity : pose.Velocity;
                    drawn.Pose.ScopeSpawn = info.ScopeSpawn; drawn.Pose.Alive = true;
                }
                else drawnDeathSources.Remove(pair.Key);
                bool bodyVisible = isLocal ? localBodyVisible : t.gameObject.activeSelf;
                // Own double-precision prediction, or Core-admitted scoped sampled P/Q/V.
                // Never treat a missing remote throttle as zero or derive it from speed.
                // Own predicted cloak timer and latest typed remote bit128 hide emissions,
                // including allies whose scoped pose legitimately remains visible.
                bool surfaceReady = bodyVisible && (isLocal || ShipFxRules.RemoteReady(
                    info.SnapshotFlags, remoteVisible, pose?.Velocity.HasValue == true));
                // Revealed Mirage decoys draw like cloaked hulls, without engine flame or trail.
                bool decoy = !isLocal && game.RevealedDecoy(pair.Key);
                if (surfaceReady)
                {
                    bool cloakedSurface = decoy || ShipSurfacePolicy.CloakBody(
                        true, isLocal, state.Skill.Cloak, info.SnapshotFlags);
                    DrawFinish(pair.Key, actor, info.Loadout, stage, cloakedSurface, game.Sector);
                    shipSurface?.Draw(pair.Key, info, actor, cloakedSurface);
                    shipShield?.Draw(pair.Key, info, actor, ShipVideoEffects.Combat(enhancedGraphics && visualCombat, !cloakedSurface), now, FlightCamera);
                }
                else { shipSurface?.Hide(pair.Key); finishSurface?.Retire(pair.Key); shipShield?.Hide(pair.Key); }
                bool fxReady = (isLocal && game.LocalAlive) || surfaceReady;
                if (fxReady)
                {
                    if (shipFx != null) shipFx.EnhancedCombat = enhancedGraphics && visualCombat;
                    shipFx?.Draw(pair.Key, info, info.ScopeSpawn, actor, t, t.position, t.rotation,
                        FlightCamera, stage, isLocal ? (float)state.Radius :
                        (actor.Capital ? 0 : (float)OriginalArt.Catalog["hulls"][(string)info.Loadout["hull"]]["r"]),
                        isLocal ? (double?)state.Throttle : info.Throttle,
                        isLocal ? state.Boosting : (info.SnapshotFlags.Value & 2) != 0,
                        isLocal ? state.EngineOff : (info.SnapshotFlags.Value & 4096) != 0,
                        isLocal ? ShipFxRules.OwnCloaked(state.Skill.Cloak) :
                            decoy || ShipFxRules.RemoteCloaked(info.SnapshotFlags),
                        shipFxFrameSeconds, visualQuality, !bodyVisible);
                }
                else shipFx?.Hide(pair.Key);
                // Only typed same-world visible actor endpoints can draw received tethers.
                bool actorCurrent = worldEffectsCurrent && info.Id == pair.Key
                    && info.ScopeGeneration == game.Generation && info.ScopeWorldEpoch == game.WorldEpoch
                    && info.ScopeMid == game.MatchMid && info.ScopeSpawn >= 0 && !info.Hidden;
                bool sourceCloaked = isLocal ? ShipFxRules.OwnCloaked(state.Skill.Cloak)
                    : ShipFxRules.RemoteCloaked(info.SnapshotFlags);
                bool fxVisible = actorCurrent && bodyVisible && !sourceCloaked
                    && (isLocal ? game.IsAdmittedOwnActor(info) && game.LocalAlive : remoteVisible && pose.Alive);
                if (fxVisible)
                    utilityEndpoints[pair.Key] = new UtilityObjectPresentation.Endpoint(pair.Key,
                        info.ScopeSpawn, objectScope, info, true, isLocal ? visualPosition : pose.P);
                if (statusFrame)
                {
                    V3? smoke = null, sourceVelocity = null;
                    if (isLocal && game.TryOwnStatusPose(out V3 ownSnapshotP, out V3 ownSnapshotV))
                    { smoke = ownSnapshotP; sourceVelocity = ownSnapshotV; }
                    else if (!isLocal && info.Samples.Count > 0)
                    {
                        var latest = info.Samples[info.Samples.Count - 1];
                        if (latest.Alive && latest.ScopeSpawn == info.ScopeSpawn && latest.Velocity.HasValue)
                        { smoke = latest.P; sourceVelocity = latest.Velocity; }
                    }
                    double? siege = null, repair = null, bulwark = null;
                    if (isLocal) game.OwnStatusTimers(out siege, out repair, out bulwark);
                    // Remote timers are NOT in typed wire telemetry: keep them absent.
                    statusParticles?.Offer(pair.Key, info, game.Generation, game.WorldEpoch, game.MatchMid,
                        info.ScopeSpawn, actor.GeometryKey, stage, isLocal ? game.LocalAlive : remoteVisible,
                        fxVisible, actor.Capital ? 190 : (double)OriginalArt.Catalog["hulls"][(string)info.Loadout["hull"]]["r"],
                        smoke, isLocal ? visualPosition : pose.P, sourceVelocity, SourceEffectsLowQuality,
                        siege, repair, bulwark);
                }
                // Browser updateHullMounts. Hidden under cloak, which only swaps hull materials.
                DrawHullMounts(pair.Key, actor, info, bodyVisible && !(surfaceReady
                    && (decoy || ShipSurfacePolicy.CloakBody(true, isLocal, state.Skill.Cloak, info.SnapshotFlags))));
                if (isLocal) ApplyLocalShadowOnly(actor, localShadowOnly);
                if (localShadowOnly)
                    selectiveBloom?.UnregisterOriginalGlowTree(actor.Model);
                // Register only the current source hull, never the gear, FX or cockpit.
                if (enhancedGraphics && t.gameObject.activeInHierarchy)
                {
                    if (bodyVisible)
                        selectiveBloom?.RegisterOriginalGlowTree(actor.Model);
                }
            }
            removedShipIds.Clear();
            foreach (var item in ships)
                if (!game.Ships.ContainsKey(item.Key))
                {
                    selectiveBloom?.UnregisterOriginalGlowTree(item.Value.gameObject);
                    var retiredVisual = item.Value.GetComponent<SectorActorVisual>();
                    if (retiredVisual) localShadowStates.Remove(retiredVisual);
                    item.Value.gameObject.SetActive(false);
                    statusParticles?.Hide(item.Key); spawnShimmer?.Remove(item.Key);
                    shipFx?.Hide(item.Key);
                    shipSurface?.Hide(item.Key);
                    finishSurface?.Retire(item.Key);
                    shipShield?.Hide(item.Key);
                    Destroy(item.Value.gameObject);
                    removedShipIds.Add(item.Key);
                }
            foreach (int id in removedShipIds)
            {
                if (boundActors.TryGetValue(id, out var retiredActor))
                    deathParticles?.Policy.ForgetActor(id, retiredActor);
                ships.Remove(id);
                boundActors.Remove(id);
                hullMounts.Remove(id);
                drawnDeathSources.Remove(id);
                combatAudioDrawSpawns.Remove(id);
            }
            cockpitView.Draw(game.LocalAlive && Cockpit && (Freecam == null || !Freecam.Active),
                FlightCamera, game, now, ReducedMotion || (damageShakeHost != null && damageShakeHost.CockpitMotionPaused));
            combatView?.Draw(game, visualPosition, now, this, localFire, visualQuality);
            deathParticles?.Draw(this, FlightCamera, Time.unscaledDeltaTime);
            if (worldEffectsCurrent)
            {
                utilityView?.Draw(game.UtilityObjects, this, utilityEndpoints, shipFxFrameSeconds, SourceEffectsLowQuality);
                bool menuOverlay = damageShakeHost != null && damageShakeHost.IsOverlayOpen;
                foreach (var entry in game.Ships)
                {
                    var info = entry.Value;
                    bool own = entry.Key == game.You;
                    bool visible = utilityEndpoints.ContainsKey(entry.Key)
                        && ships.TryGetValue(entry.Key, out var rendered) && rendered.gameObject.activeInHierarchy;
                    bool capital = ships.TryGetValue(entry.Key, out var radiusTransform)
                        && radiusTransform.GetComponent<SectorActorVisual>()?.Capital == true;
                    double r = capital ? 190 : own ? state.Radius : info.Hull != null && OriginalArt.Catalog["hulls"]?[info.Hull] != null
                        ? (double)OriginalArt.Catalog["hulls"][info.Hull]["r"] : 190;
                    var glow = game.SpawnShimmer.Read(game.ShimmerScope(info), visible, menuOverlay,
                        own && Cockpit && !(Freecam?.Active ?? false), r);
                    spawnShimmer?.Draw(entry.Key, info, info.ScopeSpawn, glow,
                        visible ? ships[entry.Key].position : Vector3.zero, FlightCamera);
                }
            }
            if (statusFrame) statusParticles?.EndFrame(this);
            double seconds = game.ServerMilliseconds(now) / 1000.0;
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
            // Source livingFrame calls the cosmetic dock actor only in the active Hub.
            // Unknown private actor, geometry or scope hides the worker; no service mutation.
            if (sectorName == "hub" && hubDockMechanic != null)
            {
                game.Ships.TryGetValue(game.You, out var dockActor);
                ships.TryGetValue(game.You, out var dockModel);
                hubDockMechanic.Tick(game, dockActor,
                    dockModel ? dockModel.GetComponent<SectorActorVisual>() : null,
                    (float)shipFxFrameSeconds);
            }
            if (sectorName == "hub" && hubMegastructure != null)
                hubMegastructure.Tick(seconds, FlightCamera);
            if (arenaMegastructure != null)
                arenaMegastructure.Tick((float)shipFxFrameSeconds);
            // SectorView can replace ore LOD meshes after accepted edits; Hub
            // subgraphs may retire between draws. Refresh owned roots only, not
            // arbitrary scene/UI renderers, after all per-frame ownership changes.
            if (selectiveBloom)
            {
                selectiveBloom.PruneSources();
                if (enhancedGraphics)
                {
                    selectiveBloom.RegisterOriginalGlowTree(root);
                    if (gateView) selectiveBloom.RegisterOriginalGlowTree(gateView.gameObject);
                }
            }
            try { RecordCompletedOwnSkillVisual(game,visualPosition); }
            catch (Exception) { ownSkillVisual=null; } // optional witness failure remains UNKNOWN
            try { ownSkillBursts?.Draw(this,Time.unscaledDeltaTime); }
            catch (Exception) { ownSkillBursts?.Dispose(); ownSkillBursts=null; }
            ApplyDamageShake(game, now);
            if (!renderScaleHost && damageShakeHost)
                renderScaleHost = damageShakeHost.GetComponent<NativeFlightRenderScale>();
            if (ultraPost)
                ultraPost.RenderScaleActive = renderScaleHost && renderScaleHost.Active;
            dynamicLights?.Tick(this, game, local, rotation, Time.unscaledDeltaTime);
            spaceDust?.Tick(FlightCamera, Position(state.Velocity),
                Position(new V3(OriginX, OriginY, OriginZ)), Time.unscaledDeltaTime);
        }

        void RetireDamageShake()
        {
            if (FlightCamera && lastDamageOffset != Vector3.zero)
                FlightCamera.transform.position -= lastDamageOffset;
            lastDamageOffset = Vector3.zero;
            damageShake.Reset();
        }

        void ApplyDamageShake(Game game, double now)
        {
            // The complete base/spectator pose and source40 listener witness have already
            // been resolved. Apply ONLY to the final flight camera, not actor/world/aim.
            lastDamageOffset = Vector3.zero; // Draw overwrites the previous camera pose.
            bool active = game.WorldPresentationCurrent && game.LocalAlive
                && Application.isFocused
                && (Freecam == null || !Freecam.Active)
                && (damageShakeHost == null || !damageShakeHost.StationInputBlocked)
                && game.Death.HasShip && game.Death.Alive && game.Death.Generation == game.Generation
                && game.Death.Epoch == game.WorldEpoch && game.Death.Ship == game.You
                && game.Death.Spawn == game.Predictor.Spawn;
            if (!active || !game.Ships.TryGetValue(game.You, out var own)
                || !own.HudHp.HasValue || !own.HudShield.HasValue)
            {
                damageShake.Reset();
                return;
            }
            var scope = new DamageCameraShake.Scope(game.Generation, game.WorldEpoch,
                game.MatchMid, game.You, game.Predictor.Spawn);
            damageShake.Raise(game.Threat.TakeShake());
            var offset = damageShake.Frame(scope, true, game.Death.WasDamaged(now),
                own.HudHp.Value, own.HudShield.Value, Time.unscaledDeltaTime, Cockpit, ReducedMotion);
            lastDamageOffset = new Vector3((float)offset.X, (float)offset.Y, 0);
            if (FlightCamera) FlightCamera.transform.position += lastDamageOffset;
        }

        void LateUpdate()
        {
            var game = trackedGame;
            // NativeApp does not call Draw after accepted left/over or transport loss.
            // Standalone pools must hide even then.
            if (game == null || !game.WorldPresentationCurrent || !game.LocalAlive
                || !Application.isFocused || Time.unscaledDeltaTime > 0.5f
                || (Freecam != null && Freecam.Active)
                || (damageShakeHost != null && damageShakeHost.StationInputBlocked))
                RetireDamageShake();
            if (game == null || !game.WorldPresentationCurrent)
            {
                utilityView?.Clear(); spawnShimmer?.Clear(); statusParticles?.Clear();
                utilityEndpoints.Clear();
            }
        }

        // SOURCE41-OWN-SKILL-HOST-BEGIN
        void RecordCompletedOwnSkillVisual(Game game,V3 position)
        {
            ownSkillVisual=null;
            if (!root || game==null || !ReferenceEquals(skillSceneWorld,game.World)
                || !boundActors.TryGetValue(game.You,out var actor) || !game.IsAdmittedOwnActor(actor)) return;
            ownSkillVisual=game.CaptureOwnSkillVisual(this,position,++ownSkillDrawOrdinal);
        }
        public void PrepareOwnSkillFeedbackFrame(Game game)
        { game?.BeginOwnSkillFeedbackFrame(ownSkillVisual); }
        public void RetireOwnSkillFeedback()
        {
            ownSkillVisual?.Game.EndOwnSkillFeedbackFrame();
            ownSkillVisual=null;
            ReleaseOwnSkillFeedbackResources();
        }
        void ReleaseOwnSkillFeedbackResources()
        {
            ownSkillResourceScope=null; ownSkillConsumedOrdinal=0;
            ownSkillBursts?.Dispose(); ownSkillBursts=null;
            if (ownSkillAudio) ownSkillAudio.Retire();
            if (ownSkillAudioRoot)
            { ownSkillAudioRoot.SetActive(false); OwnedUnityResources.Release(ownSkillAudioRoot); }
            ownSkillAudio=null; ownSkillAudioRoot=null;
        }
        public void SyncOwnSkillFeedbackScope(Game game,bool muted)
        {
            if (ownSkillVisual!=null && !ownSkillVisual.Current(game)
                || ownSkillResourceScope!=null && !ownSkillResourceScope.Current(game)) RetireOwnSkillFeedback();
            if (ownSkillAudio) ownSkillAudio.SetBus(muted);
        }
        public void ConsumeOwnSkillActivation(Game game,Game.OwnSkillActivation fact,double seconds,bool muted)
        {
            if (fact==null || !fact.Current(game) || !root || !ReferenceEquals(skillSceneWorld,game.World)
                || !ReferenceEquals(fact.Visual,ownSkillVisual) || !ReferenceEquals(fact.Visual.Owner,this)
                || fact.Ordinal<=ownSkillConsumedOrdinal) return;
            if (ownSkillResourceScope!=null && !ownSkillResourceScope.SameScope(fact.Visual))
            {
                // Do not disarm/rebind the privately published current command fact.
                ReleaseOwnSkillFeedbackResources();
            }
            ownSkillResourceScope=fact.Visual;
            ownSkillConsumedOrdinal=fact.Ordinal; // BEFORE optional allocation/callbacks; no retry/replay
            var v=fact.Visual;
            var quality=visualQuality==NativeVisualQuality.Low?SkillBurstPresentation.Quality.Low
                :visualQuality==NativeVisualQuality.Medium?SkillBurstPresentation.Quality.Medium:SkillBurstPresentation.Quality.High;
            try
            {
                if (ownSkillBursts==null) ownSkillBursts=new NativeSkillBursts(ownSkillRandom.NextDouble);
                ownSkillBursts.BeginScope(v.Generation,v.Epoch,v.Mid,v.Spawn,quality);
                ownSkillBursts.AcceptOwn(game,fact);
            }
            catch (Exception) { ownSkillBursts?.Dispose(); ownSkillBursts=null; }
            if (!SourceSkillAudioCatalog.TrySound(fact.Use.Key,out _)) return;
            try
            {
                if (!ownSkillAudio)
                {
                    ownSkillAudioRoot=new GameObject("Own skill audio (scoped)");
                    ownSkillAudioRoot.transform.SetParent(transform,false);
                    ownSkillAudio=ownSkillAudioRoot.AddComponent<NativeSkillAudio>();
                }
                var world=new SkillAudioWorld(game.Generation,game.WorldEpoch,game.MatchMid);
                var issued=new SkillAudioActor(new SkillAudioWorld(v.Generation,v.Epoch,v.Mid),v.Actor.Id,v.Spawn);
                var current=new SkillAudioActor(world,game.You,game.Predictor.Spawn);
                ownSkillAudio.Play(fact.Use.Key,issued,current,world,true,null,Vector3.zero,seconds,muted);
            }
            catch (Exception)
            {
                if (ownSkillAudio) ownSkillAudio.Retire();
                if (ownSkillAudioRoot)
                { ownSkillAudioRoot.SetActive(false); OwnedUnityResources.Release(ownSkillAudioRoot); }
                ownSkillAudio=null; ownSkillAudioRoot=null;
            }
        }
        // SOURCE41-OWN-SKILL-HOST-END

        public void SetSkillAudioBus(bool muted) { if (ownSkillAudio) ownSkillAudio.SetBus(muted); }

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

        // Parts live under the hull model: a remesh drops them with it, and a new accepted
        // mount object (e:lo) replaces them. Capitals have no mounts.
        readonly Dictionary<int, (GameObject model, JObject mount, GameObject parts)> hullMounts =
            new Dictionary<int, (GameObject, JObject, GameObject)>();
        Material mountMetal, mountBand, mountStripe;

        void DrawHullMounts(int id, SectorActorVisual actor, RemoteShip info, bool visible)
        {
            if (!actor.Model || actor.Capital) return;
            if (!hullMounts.TryGetValue(id, out var entry) || entry.model != actor.Model
                || !ReferenceEquals(entry.mount, info.Mount))
            {
                if (entry.parts) { entry.parts.SetActive(false); OwnedUnityResources.Release(entry.parts); }
                if (info.Mount != null && !mountMetal)
                {
                    mountMetal = MountMaterial(OriginalArt.ColorOf("#586574"), Color.black);
                    mountBand = MountMaterial(OriginalArt.ColorOf("#a6b7c1"), Color.black);
                    // MeshBasicMaterial in the browser: unlit, so emissive only.
                    mountStripe = MountMaterial(Color.black, OriginalArt.ColorOf("#e49c4e"));
                }
                entry = (actor.Model, info.Mount, info.Mount == null ? null : NativeHullMounts.Build(
                    actor.Model, (string)info.Loadout["hull"], (string)info.Loadout["skin"], info.Mount,
                    mountMetal, mountBand, mountStripe));
                hullMounts[id] = entry;
            }
            if (entry.parts && entry.parts.activeSelf != visible) entry.parts.SetActive(visible);
        }

        static Material MountMaterial(Color color, Color emissive)
        {
            var material = new Material(OriginalArt.Lit) { color = color };
            material.SetColor("_EmissionColor", emissive);
            return material;
        }

        void ApplyLocalShadowOnly(SectorActorVisual actor, bool shadowOnly)
        {
            if (!actor || !actor.Model) return;
            if (localShadowStates.TryGetValue(actor, out var prev)
                && prev.model == actor.Model && prev.shadowOnly == shadowOnly)
                return;
            localShadowStates[actor] = (actor.Model, shadowOnly);
            var glowShader = OriginalArt.Glow ? OriginalArt.Glow.shader : null;
            ApplyShadowModeToHierarchy(actor.Model, shadowOnly, glowShader);
            if (actor.Gear && actor.Gear.Assembly && !actor.Gear.Assembly.IsChildOf(actor.Model.transform))
                ApplyShadowModeToHierarchy(actor.Gear.Assembly.gameObject, shadowOnly, glowShader);
        }

        void ApplyShadowModeToHierarchy(GameObject hierarchy, bool shadowOnly, Shader glowShader)
        {
            shadowOnlyRenderers.Clear();
            hierarchy.GetComponentsInChildren(true, shadowOnlyRenderers);
            for (int i = 0; i < shadowOnlyRenderers.Count; i++)
            {
                var r = shadowOnlyRenderers[i];
                if (!r) continue;
                bool isGlow = glowShader != null && r.sharedMaterial != null && r.sharedMaterial.shader == glowShader;
                if (shadowOnly)
                {
                    if (isGlow)
                    {
                        r.enabled = false;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }
                    else
                    {
                        r.enabled = true;
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                        r.receiveShadows = false;
                    }
                }
                else
                {
                    r.enabled = true;
                    if (isGlow)
                    {
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        r.receiveShadows = false;
                    }
                    else
                    {
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                        r.receiveShadows = true;
                    }
                }
            }
            shadowOnlyRenderers.Clear();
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
        GUIStyle projectedLabelStyle;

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
            float scale = NativeHUD.HudScale;
            if (scale <= 0f) return;
            if (projectedLabelStyle == null)
            {
                projectedLabelStyle = NativeFonts.Apply(new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    richText = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    margin = new RectOffset(0, 0, 0, 0),
                }, NativeFonts.Face.ChakraRegular);
                projectedLabelStyle.normal.textColor = Color.white;
            }
            projectedLabelStyle.fontSize = Mathf.Max(9, Mathf.RoundToInt(12f * scale));
            float labelW = 220f * scale, labelH = 28f * scale;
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
                var label = new Rect(point.x - labelW * .5f, Screen.height - point.y - 32f * scale, labelW, labelH);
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
                string labelText = pair.Value.Name + " · " + Math.Round(distance) + "m";
                GUI.Label(
                    label,
                    labelText,
                    NativeFonts.ForText(projectedLabelStyle, labelText)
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
            DisposeStaticArtCache();
            if (FlightCamera)
                OwnedUnityResources.Release(FlightCamera.gameObject);
            ReleaseShadowPolicy();
            Shader.SetGlobalFloat("_Qub3UltraFx", 0f);
            OwnedUnityResources.Release(mountMetal);
            OwnedUnityResources.Release(mountBand);
            OwnedUnityResources.Release(mountStripe);
            sky?.Clear();

        }
    }
}
