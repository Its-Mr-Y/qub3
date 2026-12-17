using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    /// <summary>
    /// Real-time pooled Unity point lights for player thrusters, mining impact glow,
    /// transient combat/explosion flashes, and nearby sector landmarks.
    /// Zero per-frame managed allocations; High caps at 3 active lights, Ultra uses up to 8,
    /// and Cinematic uses up to 12 ForcePixel lights.
    /// </summary>
    public sealed class NativeDynamicLights : MonoBehaviour
    {
        const int TotalLights = 12;
        const int EngineLightIndex = 0;
        const int MiningLightIndex = 1;
        const int TransientStart = 2;
        const int MaxTransientLights = 6;
        const int UltraTransientLights = 4;
        const int LandmarkStart = 8;
        const int MaxLandmarkLights = 4;
        const int UltraLandmarkLights = 2;
        const float LandmarkMaxDistance = 180f;
        const float CinematicLandmarkMaxDistance = 240f;
        const float LandmarkFadeSpan = 35f;
        const int FlightCullingMask = ~((1 << 26) | (1 << 27) | (1 << 28) | (1 << 29));

        struct TransientSlot
        {
            public bool Active;
            public Vector3 Position;
            public Color Color;
            public float CurrentIntensity;
            public float Range;
            public float Duration;
        }

        struct PendingWireFlash
        {
            public V3 WirePosition;
            public Color Color;
            public float Intensity;
            public float Range;
            public float Duration;
        }

        struct LandmarkEntry
        {
            public V3 WirePosition;
            public string Destination;
            public Color Color;
        }

        readonly Light[] lights = new Light[TotalLights];
        readonly GameObject[] lightObjects = new GameObject[TotalLights];
        readonly TransientSlot[] transientSlots = new TransientSlot[MaxTransientLights];
        readonly PendingWireFlash[] pendingWireFlashes = new PendingWireFlash[16];
        readonly LandmarkEntry[] cachedGates = new LandmarkEntry[SectorGateVisual.MaxGates];
        readonly bool[] landmarkHas = new bool[MaxLandmarkLights];
        readonly float[] landmarkDistSq = new float[MaxLandmarkLights];
        readonly Vector3[] landmarkPos = new Vector3[MaxLandmarkLights];
        readonly Color[] landmarkCol = new Color[MaxLandmarkLights];

        static readonly Color DefaultThrusterColor = new Color(0.28f, 0.85f, 1.00f);
        static readonly Color BoostSurgeColor = new Color(0.80f, 0.97f, 1.00f);
        static readonly Color MiningPlasmaColor = new Color(1.00f, 0.56f, 0.14f);
        static readonly Color MiningPlasmaHotColor = new Color(1.00f, 0.76f, 0.30f);
        static readonly Color NormalGateColor = new Color(0.35f, 0.90f, 1.00f);
        static readonly Color RimGateColor = new Color(1.00f, 0.22f, 0.16f);
        static readonly Color HubCoreColor = new Color(0.37f, 0.97f, 0.90f);
        static readonly Color BeaconNeutralColor = new Color(0.533f, 0.600f, 0.667f);
        static readonly Color BeaconAllyColor = new Color(0.243f, 0.910f, 0.824f);
        static readonly Color BeaconEnemyColor = new Color(1.000f, 0.353f, 0.298f);
        static readonly Color BeaconCaptureColor = new Color(1.000f, 0.824f, 0.239f);

        static Color[] enginePalette;
        static bool enginePaletteTried;

        bool enhanced;
        int qualityLevel;
        bool combatFx = true;
        bool poolCreated;
        float clock;

        float engineIntensitySmoothed;
        float engineRangeSmoothed;
        bool engineWasOn;

        JObject lastOwnLoadout;
        Color cachedOwnEngineColor = DefaultThrusterColor;

        Game trackedGame;
        int trackedGeneration = -1;
        long trackedEpoch = -1;
        int trackedMid = -1;
        int trackedSpawn = -1;
        double lastObservedBoltBorn = -1;

        World cachedGateWorld;
        long cachedGateEpoch = -1;
        int cachedGateMid = -1;
        int cachedGateCount;

        int pendingHead;
        int pendingCount;

        MiningView cachedMiningView;
        GameObject miningBeamObject;
        Transform miningBeamTransform;
        float miningLookupCooldown;

        bool explicitMiningSet;
        bool explicitMiningActive;
        Vector3 explicitMiningPos;
        Color explicitMiningColor;

        public int ActiveLightCount
        {
            get
            {
                if (!poolCreated) return 0;
                int count = 0;
                for (int i = 0; i < TotalLights; i++)
                    if (lights[i] && lights[i].enabled) count++;
                return count;
            }
        }

        bool IsEnabled => enhanced && qualityLevel >= 2;
        bool IsUltra => qualityLevel >= 3;
        bool IsCinematic => qualityLevel >= 4;

        public void Configure(bool enhanced, int qualityLevel, bool combatFx)
        {
            this.enhanced = enhanced;
            this.qualityLevel = qualityLevel;
            this.combatFx = combatFx;

            if (!IsEnabled || !combatFx)
            {
                ClearTransientsOnly();
            }

            if (!IsEnabled)
            {
                DisableAllLights();
                engineWasOn = false;
                engineIntensitySmoothed = 0f;
            }
            else if (poolCreated)
            {
                LightRenderMode mode = IsUltra ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
                for (int i = 0; i < TotalLights; i++)
                    if (lights[i]) lights[i].renderMode = mode;
            }
        }

        /// <summary>
        /// Optional explicit hook if a caller pushes mining beam impact directly.
        /// </summary>
        public void SetMiningImpact(bool active, Vector3 worldPos, Color? tint = null)
        {
            explicitMiningSet = true;
            explicitMiningActive = active && Finite(worldPos);
            explicitMiningPos = worldPos;
            explicitMiningColor = tint ?? MiningPlasmaColor;
        }

        public void PulseCombatLight(Vector3 worldPos, Color color, float intensity, float range, float duration)
        {
            if (!IsEnabled || !combatFx || !Finite(worldPos)) return;
            if (!Finite(intensity) || !Finite(range) || !Finite(duration) || intensity <= 0f || range <= 0f)
                return;

            int cap = IsCinematic ? MaxTransientLights : IsUltra ? UltraTransientLights : 2;
            float clampedIntensity = Mathf.Clamp(intensity, 0.05f, 12f);
            float clampedRange = Mathf.Clamp(range, 2f, 200f);
            float clampedDuration = Mathf.Clamp(duration, 0.02f, 2f);

            int target = -1;
            float weakestScore = float.MaxValue;
            for (int i = 0; i < cap; i++)
            {
                if (!transientSlots[i].Active || transientSlots[i].CurrentIntensity <= 0.02f)
                {
                    target = i;
                    break;
                }
                if (transientSlots[i].CurrentIntensity < weakestScore)
                {
                    weakestScore = transientSlots[i].CurrentIntensity;
                    target = i;
                }
            }

            if (target < 0) return;
            if (transientSlots[target].Active && transientSlots[target].CurrentIntensity > clampedIntensity * 1.25f)
                return;

            transientSlots[target] = new TransientSlot
            {
                Active = true,
                Position = worldPos,
                Color = color,
                CurrentIntensity = clampedIntensity,
                Range = clampedRange,
                Duration = clampedDuration,
            };
        }

        public void Rebase(Vector3 shift)
        {
            if (!Finite(shift)) return;
            for (int i = 0; i < MaxTransientLights; i++)
            {
                if (!transientSlots[i].Active) continue;
                transientSlots[i].Position += shift;
                Light light = lights[TransientStart + i];
                if (light) light.transform.position = transientSlots[i].Position;
            }
            if (explicitMiningActive)
                explicitMiningPos += shift;
        }

        public void Tick(WorldView view, Qub3.Native.Game game, Vector3 shipLocalPos, Quaternion shipRot, float dt)
        {
            if (!IsEnabled)
            {
                DisableAllLights();
                return;
            }

            EnsurePool();
            float stepDt = Finite(dt) ? Mathf.Clamp(dt, 0f, 0.1f) : 0.016f;
            clock += stepDt;

            BindGame(game);
            if (game == null || !game.Playing || game.World == null || !game.World.Ready)
            {
                ClearTransientsOnly();
                DisableAllLights();
                engineWasOn = false;
                engineIntensitySmoothed = 0f;
                return;
            }

            if (trackedGeneration != game.Generation || trackedEpoch != game.WorldEpoch
                || trackedMid != game.MatchMid || trackedSpawn != game.Predictor.Spawn)
            {
                trackedGeneration = game.Generation;
                trackedEpoch = game.WorldEpoch;
                trackedMid = game.MatchMid;
                trackedSpawn = game.Predictor.Spawn;
                lastObservedBoltBorn = -1;
                ClearTransientsOnly();
            }

            bool ultra = IsUltra;
            LightRenderMode renderMode = ultra ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            Vector3 camPos = view != null && view.FlightCamera ? view.FlightCamera.transform.position : shipLocalPos;
            if (!Finite(camPos)) camPos = shipLocalPos;

            int activeOnHigh = 0;

            // Light 0 — Player Engine / Thruster Glow
            if (UpdateEngineLight(game, shipLocalPos, shipRot, stepDt, ultra, renderMode))
                activeOnHigh++;

            // Light 1 — Mining Beam Impact Light
            if (UpdateMiningLight(game, stepDt, ultra, renderMode))
                activeOnHigh++;

            // Lights 2..5 — Pooled Transient Combat / Explosion / Weapon Flash Lights
            UpdateCombatLights(view, game, camPos, stepDt, ultra, renderMode, activeOnHigh);

            // Lights 6..7 — Nearest Landmark Accent Lights (Ultra only)
            UpdateLandmarkLights(view, game, camPos, ultra, renderMode);
        }

        public void Clear()
        {
            BindGame(null);
            trackedGeneration = -1;
            trackedEpoch = -1;
            trackedMid = -1;
            trackedSpawn = -1;
            lastObservedBoltBorn = -1;

            cachedGateWorld = null;
            cachedGateEpoch = -1;
            cachedGateMid = -1;
            cachedGateCount = 0;

            lastOwnLoadout = null;
            cachedOwnEngineColor = DefaultThrusterColor;

            miningBeamObject = null;
            miningBeamTransform = null;
            miningLookupCooldown = 0f;
            explicitMiningSet = false;
            explicitMiningActive = false;

            engineWasOn = false;
            engineIntensitySmoothed = 0f;
            engineRangeSmoothed = 0f;
            clock = 0f;

            ClearTransientsOnly();
            DestroyPool();
        }

        void OnDestroy() => Clear();

        void EnsurePool()
        {
            if (poolCreated) return;
            poolCreated = true;
            LightRenderMode mode = IsUltra ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            for (int i = 0; i < TotalLights; i++)
            {
                var go = new GameObject("QUB3 Dynamic Light " + i);
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Point;
                l.shadows = LightShadows.None;
                l.renderMode = mode;
                l.cullingMask = FlightCullingMask;
                l.enabled = false;
                l.intensity = 0f;
                l.range = 10f;
                lightObjects[i] = go;
                lights[i] = l;
            }
        }

        void DisableAllLights()
        {
            if (!poolCreated) return;
            for (int i = 0; i < TotalLights; i++)
                if (lights[i]) lights[i].enabled = false;
        }

        void DestroyPool()
        {
            if (!poolCreated) return;
            poolCreated = false;
            for (int i = 0; i < TotalLights; i++)
            {
                if (lightObjects[i])
                {
                    lightObjects[i].SetActive(false);
                    OwnedUnityResources.Release(lightObjects[i]);
                }
                lightObjects[i] = null;
                lights[i] = null;
            }
        }

        void ClearTransientsOnly()
        {
            for (int i = 0; i < MaxTransientLights; i++)
            {
                transientSlots[i] = default;
                if (poolCreated && lights[TransientStart + i])
                    lights[TransientStart + i].enabled = false;
            }
            pendingHead = 0;
            pendingCount = 0;
        }

        bool UpdateEngineLight(Game game, Vector3 shipLocalPos, Quaternion shipRot, float dt, bool ultra, LightRenderMode renderMode)
        {
            Light light = lights[EngineLightIndex];
            if (!light) return false;

            FlightState state = game.Predictor?.State;
            bool visible = game.LocalAlive && state != null && !state.EngineOff
                && !ShipFxRules.OwnCloaked(state.Skill.Cloak) && Finite(shipLocalPos);
            if (!visible)
            {
                light.enabled = false;
                engineWasOn = false;
                engineIntensitySmoothed = 0f;
                return false;
            }

            Vector3 tailPos = shipLocalPos - shipRot * Vector3.forward * 4.5f;
            float throttle = Mathf.Clamp01((float)state.Throttle);
            float speedNorm = state.Speed > 1e-3 ? Mathf.Clamp01((float)(state.Velocity.Length / state.Speed)) : 0f;
            float drive = Mathf.Max(throttle, speedNorm * 0.65f);
            bool boosting = state.Boosting;

            float targetRange;
            float targetIntensity;
            if (ultra)
            {
                targetRange = boosting ? 48f : Mathf.Lerp(24f, 34f, drive);
                targetIntensity = boosting ? 4.2f : Mathf.Lerp(1.6f, 2.7f, drive);
            }
            else
            {
                targetRange = boosting ? 30f : Mathf.Lerp(18f, 24f, drive);
                targetIntensity = boosting ? 2.4f : Mathf.Lerp(1.0f, 1.65f, drive);
            }

            if (!engineWasOn)
            {
                engineIntensitySmoothed = targetIntensity;
                engineRangeSmoothed = targetRange;
                engineWasOn = true;
            }
            else
            {
                float blend = 1f - Mathf.Exp(-dt * 14f);
                engineIntensitySmoothed = Mathf.Lerp(engineIntensitySmoothed, targetIntensity, blend);
                engineRangeSmoothed = Mathf.Lerp(engineRangeSmoothed, targetRange, blend);
            }

            Color baseColor = ResolveOwnEngineColor(game);
            Color cruiseColor = Color.Lerp(baseColor, DefaultThrusterColor, 0.25f);
            Color finalColor = Color.Lerp(cruiseColor, BoostSurgeColor, boosting ? 0.72f : drive * 0.14f);
            float flicker = 1f + 0.045f * Mathf.Sin(clock * 26f) + 0.025f * Mathf.Cos(clock * 43f);

            light.enabled = true;
            light.renderMode = renderMode;
            light.transform.position = tailPos;
            light.color = finalColor;
            light.range = engineRangeSmoothed;
            light.intensity = engineIntensitySmoothed * flicker;
            return true;
        }

        bool UpdateMiningLight(Game game, float dt, bool ultra, LightRenderMode renderMode)
        {
            Light light = lights[MiningLightIndex];
            if (!light) return false;

            bool miningActive = false;
            Vector3 impactPos = Vector3.zero;
            Color tint = MiningPlasmaColor;

            if (explicitMiningSet)
            {
                miningActive = explicitMiningActive;
                impactPos = explicitMiningPos;
                tint = explicitMiningColor;
                explicitMiningSet = false;
            }
            else if (game.LocalAlive && game.MiningSupported && game.Sector != "hub")
            {
                if (!miningBeamObject)
                {
                    miningLookupCooldown -= dt;
                    if (miningLookupCooldown <= 0f)
                    {
                        miningLookupCooldown = 0.12f;
                        miningBeamObject = GameObject.Find("QUB3 local mining beam");
                        miningBeamTransform = miningBeamObject ? miningBeamObject.transform : null;
                        if (!cachedMiningView) cachedMiningView = GetComponent<MiningView>();
                    }
                }

                if (miningBeamObject && miningBeamObject.activeInHierarchy && miningBeamTransform)
                {
                    float beamLen = miningBeamTransform.localScale.y;
                    // Confirmed miss beams have length >= MineRange (170m); rock impacts are strictly shorter.
                    bool hasHit = beamLen > 0.5f && (beamLen < 169.5f
                        || (cachedMiningView != null && !string.IsNullOrEmpty(cachedMiningView.Readout)));
                    if (hasHit)
                    {
                        Vector3 dir = (miningBeamTransform.rotation * Vector3.up).normalized;
                        Vector3 end = miningBeamTransform.position + dir * (beamLen * 0.5f);
                        float pullback = Mathf.Min(0.65f, beamLen * 0.25f);
                        impactPos = end - dir * pullback;
                        miningActive = Finite(impactPos);
                    }
                }
            }

            if (!miningActive)
            {
                light.enabled = false;
                return false;
            }

            float wave18 = Mathf.Sin(clock * (18f * Mathf.PI * 2f));
            float wave31 = Mathf.Cos(clock * (31f * Mathf.PI * 2f));
            float flicker = 0.88f + 0.12f * (0.7f * wave18 + 0.3f * wave31);

            light.enabled = true;
            light.renderMode = renderMode;
            light.transform.position = impactPos;
            light.color = Color.Lerp(tint, MiningPlasmaHotColor, 0.35f + 0.35f * wave18);
            light.range = (ultra ? 38f : 24f) * (0.96f + 0.04f * wave18);
            light.intensity = (ultra ? 3.4f : 2.0f) * flicker;
            return true;
        }

        void UpdateCombatLights(WorldView view, Game game, Vector3 camPos, float dt, bool ultra, LightRenderMode renderMode, int activeBeforeCombat)
        {
            if (!combatFx)
            {
                for (int i = 0; i < MaxTransientLights; i++)
                    if (lights[TransientStart + i]) lights[TransientStart + i].enabled = false;
                return;
            }

            FlushPendingWireFlashes(view);
            DetectLiveCombatLights(view, game, camPos, ultra);

            int poolCap = IsCinematic ? MaxTransientLights : ultra ? UltraTransientLights : 2;
            for (int i = 0; i < MaxTransientLights; i++)
            {
                if (i >= poolCap)
                {
                    transientSlots[i].Active = false;
                    transientSlots[i].CurrentIntensity = 0f;
                    continue;
                }
                if (!transientSlots[i].Active) continue;
                transientSlots[i].CurrentIntensity *= Mathf.Exp(-dt / transientSlots[i].Duration);
                if (transientSlots[i].CurrentIntensity <= 0.02f)
                {
                    transientSlots[i].Active = false;
                    transientSlots[i].CurrentIntensity = 0f;
                }
            }

            int enabledBudget = ultra ? poolCap : Mathf.Max(0, 3 - activeBeforeCombat);
            if (ultra)
            {
                for (int i = 0; i < MaxTransientLights; i++)
                {
                    if (i < poolCap)
                        ApplyTransientToLight(lights[TransientStart + i], transientSlots[i], renderMode);
                    else if (lights[TransientStart + i])
                        lights[TransientStart + i].enabled = false;
                }
            }
            else
            {
                // High tier: respect 3-light total cap while keeping strongest transient flashes lit.
                int bestA = -1, bestB = -1;
                float scoreA = 0f, scoreB = 0f;
                for (int i = 0; i < 2; i++)
                {
                    if (!transientSlots[i].Active) continue;
                    float s = transientSlots[i].CurrentIntensity;
                    if (s > scoreA) { bestB = bestA; scoreB = scoreA; bestA = i; scoreA = s; }
                    else if (s > scoreB) { bestB = i; scoreB = s; }
                }

                for (int i = 0; i < MaxTransientLights; i++)
                {
                    Light light = lights[TransientStart + i];
                    if (!light) continue;
                    bool allowed = i < 2 && ((enabledBudget >= 1 && i == bestA) || (enabledBudget >= 2 && i == bestB));
                    if (allowed && transientSlots[i].Active)
                        ApplyTransientToLight(light, transientSlots[i], renderMode);
                    else
                        light.enabled = false;
                }
            }
        }

        static void ApplyTransientToLight(Light light, TransientSlot slot, LightRenderMode renderMode)
        {
            if (!light) return;
            if (!slot.Active || slot.CurrentIntensity <= 0.02f)
            {
                light.enabled = false;
                return;
            }
            light.enabled = true;
            light.renderMode = renderMode;
            light.transform.position = slot.Position;
            light.color = slot.Color;
            light.intensity = slot.CurrentIntensity;
            light.range = slot.Range;
        }

        void FlushPendingWireFlashes(WorldView view)
        {
            while (pendingCount > 0)
            {
                PendingWireFlash f = pendingWireFlashes[pendingHead];
                pendingHead = (pendingHead + 1) % pendingWireFlashes.Length;
                pendingCount--;
                Vector3 localPos = ToUnity(view, f.WirePosition);
                PulseCombatLight(localPos, f.Color, f.Intensity, f.Range, f.Duration);
            }
        }

        void DetectLiveCombatLights(WorldView view, Game game, Vector3 camPos, bool ultra)
        {
            CombatPresentation combat = game.Combat;
            if (combat == null) return;

            double now = Time.realtimeSinceStartupAsDouble;
            double newestBorn = lastObservedBoltBorn;
            float maxBoltRangeSq = 140f * 140f;

            int closestRocketIdx = -1;
            float closestRocketDistSq = 95f * 95f;
            Vector3 closestRocketPos = Vector3.zero;

            for (int i = 0; i < combat.BoltCount; i++)
            {
                CombatPresentation.Bolt b = combat.GetBolt(i);
                Vector3 unityPos = ToUnity(view, b.Position);
                if (!Finite(unityPos)) continue;
                float distSq = (unityPos - camPos).sqrMagnitude;
                if (distSq > maxBoltRangeSq) continue;

                if (b.Born > newestBorn) newestBorn = b.Born;

                if (b.Owner != game.You && b.Born > lastObservedBoltBorn && (now - b.Born) < 0.12)
                {
                    Color c = IntRgb(CombatPresentation.Styles[(int)b.Weapon].Color);
                    float intensity = b.Weapon == CombatWeapon.Rocket ? (ultra ? 3.2f : 2.1f)
                        : b.Weapon == CombatWeapon.Mag ? (ultra ? 3.0f : 2.0f)
                        : (ultra ? 2.2f : 1.5f);
                    PulseCombatLight(unityPos, c, intensity, ultra ? 26f : 18f, 0.08f);
                }

                if (b.Weapon == CombatWeapon.Rocket && distSq < closestRocketDistSq)
                {
                    closestRocketDistSq = distSq;
                    closestRocketIdx = i;
                    closestRocketPos = unityPos;
                }
            }

            if (newestBorn > lastObservedBoltBorn)
                lastObservedBoltBorn = newestBorn;

            if (closestRocketIdx >= 0)
            {
                float rocketFlicker = 0.88f + 0.12f * Mathf.Sin(clock * 42f);
                PulseCombatLight(closestRocketPos, IntRgb(CombatPresentation.Styles[(int)CombatWeapon.Rocket].Color),
                    (ultra ? 2.1f : 1.35f) * rocketFlicker, ultra ? 24f : 16f, 0.06f);
            }

            // Detect fresh remote laser beam origin flash near camera.
            for (int i = 0; i < combat.BeamCount; i++)
            {
                CombatPresentation.Beam beam = combat.GetBeam(i);
                if (beam.Id == game.You || (now - beam.Born) > 0.08) continue;
                if (!game.Ships.TryGetValue(beam.Id, out RemoteShip ship) || ship.Hidden) continue;
                if (ship.Samples.Count == 0) continue;
                RemoteSample latest = ship.Samples[ship.Samples.Count - 1];
                if (!latest.Alive) continue;
                Vector3 shooterPos = ToUnity(view, latest.P);
                if (!Finite(shooterPos) || (shooterPos - camPos).sqrMagnitude > maxBoltRangeSq) continue;
                PulseCombatLight(shooterPos, IntRgb(CombatPresentation.Styles[(int)CombatWeapon.Laser].Color),
                    ultra ? 2.2f : 1.5f, ultra ? 24f : 17f, 0.07f);
            }
        }

        void UpdateLandmarkLights(WorldView view, Game game, Vector3 camPos, bool ultra, LightRenderMode renderMode)
        {
            if (!ultra)
            {
                for (int i = 0; i < MaxLandmarkLights; i++)
                    if (lights[LandmarkStart + i]) lights[LandmarkStart + i].enabled = false;
                return;
            }

            EnsureGateCache(game);

            bool cinematic = IsCinematic;
            int budget = cinematic ? MaxLandmarkLights : UltraLandmarkLights;
            float maxDist = cinematic ? CinematicLandmarkMaxDistance : LandmarkMaxDistance;
            float maxDistSq = maxDist * maxDist;

            for (int i = 0; i < MaxLandmarkLights; i++)
            {
                landmarkHas[i] = false;
                landmarkDistSq[i] = maxDistSq;
                landmarkPos[i] = Vector3.zero;
                landmarkCol[i] = Color.white;
            }

            // 1) Active Jump Gates
            for (int i = 0; i < cachedGateCount; i++)
            {
                Vector3 p = ToUnity(view, game.World.GatePosition(cachedGates[i].Destination, cachedGates[i].WirePosition));
                ConsiderLandmark(p, cachedGates[i].Color, camPos, budget, maxDistSq);
            }

            // 2) Domination Beacons (when in dom arena)
            CompetitiveMatchState matches = game.Matches;
            if (game.Sector == "dom" && ArenaPresentation.CanShow(
                    matches, game.Generation, game.WorldEpoch, game.MatchMid, game.Sector,
                    game.Session != null && game.Session.Connected, game.Playing,
                    game.World != null && game.World.Ready, false)
                && matches.Mode == "dom"
                && matches.Beacons != null && matches.Beacons.Count == ArenaPresentation.Count)
            {
                for (int i = 0; i < ArenaPresentation.Count; i++)
                {
                    CompetitiveMatchState.Beacon b = matches.Beacons[i];
                    Vector3 p = ToUnity(view, ArenaPresentation.Positions[i]);
                    Color c = b.State == 1 ? BeaconCaptureColor
                        : b.Owner < 0 ? BeaconNeutralColor
                        : b.Owner == matches.Team ? BeaconAllyColor
                        : BeaconEnemyColor;
                    ConsiderLandmark(p, c, camPos, budget, maxDistSq);
                }
            }

            // 3) Hub central spire core & upper halo ring
            if (game.Sector == "hub")
            {
                V3 camWire = view != null
                    ? new V3(view.OriginX + camPos.x, view.OriginY + camPos.y, view.OriginZ - camPos.z)
                    : new V3(camPos.x, camPos.y, -camPos.z);

                double radial = Math.Sqrt(camWire.X * camWire.X + camWire.Z * camWire.Z);
                double ux = radial > 1e-3 ? camWire.X / radial : 0.0;
                double uz = radial > 1e-3 ? camWire.Z / radial : 1.0;

                double yClamped = Math.Max(-450.0, Math.Min(950.0, camWire.Y));
                double spireR = 230.0 - Math.Abs(yClamped - 250.0) * 212.0 / 750.0;
                V3 coreWire = new V3(ux * (spireR + 4.0), yClamped, uz * (spireR + 4.0));
                ConsiderLandmark(ToUnity(view, coreWire), HubCoreColor, camPos, budget, maxDistSq);

                V3 haloWire = new V3(ux * 330.0, 550.0, uz * 330.0);
                ConsiderLandmark(ToUnity(view, haloWire), HubCoreColor, camPos, budget, maxDistSq);
            }

            for (int i = 0; i < MaxLandmarkLights; i++)
            {
                if (i < budget)
                    ApplyLandmarkLight(lights[LandmarkStart + i], landmarkHas[i], landmarkPos[i], landmarkCol[i], landmarkDistSq[i], maxDist, cinematic ? 145f : 115f, cinematic ? 3.2f : 2.8f, renderMode);
                else if (lights[LandmarkStart + i])
                    lights[LandmarkStart + i].enabled = false;
            }
        }

        void ConsiderLandmark(Vector3 candidatePos, Color candidateColor, Vector3 camPos, int budget, float maxDistSq)
        {
            if (!Finite(candidatePos)) return;
            float dSq = (candidatePos - camPos).sqrMagnitude;
            if (dSq >= maxDistSq) return;

            for (int i = 0; i < budget; i++)
            {
                if (!landmarkHas[i] || dSq < landmarkDistSq[i])
                {
                    for (int j = budget - 1; j > i; j--)
                    {
                        landmarkHas[j] = landmarkHas[j - 1];
                        landmarkDistSq[j] = landmarkDistSq[j - 1];
                        landmarkPos[j] = landmarkPos[j - 1];
                        landmarkCol[j] = landmarkCol[j - 1];
                    }
                    landmarkHas[i] = true;
                    landmarkDistSq[i] = dSq;
                    landmarkPos[i] = candidatePos;
                    landmarkCol[i] = candidateColor;
                    return;
                }
            }
        }

        static void ApplyLandmarkLight(Light light, bool active, Vector3 pos, Color color, float distSq, float maxDist, float lightRange, float baseIntensity, LightRenderMode renderMode)
        {
            if (!light) return;
            if (!active)
            {
                light.enabled = false;
                return;
            }
            float dist = Mathf.Sqrt(distSq);
            float fade = Mathf.Clamp01((maxDist - dist) / LandmarkFadeSpan);
            if (fade <= 0.01f)
            {
                light.enabled = false;
                return;
            }
            light.enabled = true;
            light.renderMode = renderMode;
            light.transform.position = pos;
            light.color = color;
            light.range = lightRange;
            light.intensity = baseIntensity * fade;
        }

        void EnsureGateCache(Game game)
        {
            World world = game.World;
            if (ReferenceEquals(cachedGateWorld, world) && cachedGateEpoch == game.WorldEpoch && cachedGateMid == game.MatchMid)
                return;

            cachedGateWorld = world;
            cachedGateEpoch = game.WorldEpoch;
            cachedGateMid = game.MatchMid;
            cachedGateCount = 0;

            JArray gates = world?.Gates;
            if (gates == null) return;

            for (int i = 0; i < gates.Count && cachedGateCount < cachedGates.Length; i++)
            {
                if (!(gates[i] is JObject item)) continue;
                if (!(item["p"] is JArray p) || p.Count != 3) continue;
                try
                {
                    double x = (double)p[0];
                    double y = (double)p[1];
                    double z = (double)p[2];
                    if (double.IsNaN(x) || double.IsInfinity(x) || double.IsNaN(y) || double.IsInfinity(y)
                        || double.IsNaN(z) || double.IsInfinity(z))
                        continue;
                    string to = item["to"]?.Type == JTokenType.String ? (string)item["to"] : null;
                    cachedGates[cachedGateCount++] = new LandmarkEntry
                    {
                        WirePosition = new V3(x, y, z),
                        Destination = to,
                        Color = to == "greenhouse" ? SectorGateVisual.GreenhouseBeacon
                            : to == "gravlab" ? SectorGateVisual.GravityBeacon
                            : to == "rim" ? RimGateColor : NormalGateColor,
                    };
                }
                catch (Exception) { }
            }
        }

        void BindGame(Game game)
        {
            if (ReferenceEquals(trackedGame, game)) return;
            if (trackedGame != null)
            {
                trackedGame.ProjectileBlastAccepted -= OnProjectileBlastAccepted;
                trackedGame.CombatImpactAccepted -= OnCombatImpactAccepted;
                trackedGame.OwnGunCommandAccepted -= OnOwnGunCommandAccepted;
                trackedGame.DeathBurstAccepted -= OnDeathBurstAccepted;
            }
            trackedGame = game;
            if (trackedGame != null)
            {
                trackedGame.ProjectileBlastAccepted += OnProjectileBlastAccepted;
                trackedGame.CombatImpactAccepted += OnCombatImpactAccepted;
                trackedGame.OwnGunCommandAccepted += OnOwnGunCommandAccepted;
                trackedGame.DeathBurstAccepted += OnDeathBurstAccepted;
            }
        }

        void EnqueueWireFlash(V3 wirePos, Color color, float intensity, float range, float duration)
        {
            if (!IsEnabled || !combatFx) return;
            if (double.IsNaN(wirePos.X) || double.IsInfinity(wirePos.X)
                || double.IsNaN(wirePos.Y) || double.IsInfinity(wirePos.Y)
                || double.IsNaN(wirePos.Z) || double.IsInfinity(wirePos.Z))
                return;

            int writeIdx;
            if (pendingCount < pendingWireFlashes.Length)
            {
                writeIdx = (pendingHead + pendingCount) % pendingWireFlashes.Length;
                pendingCount++;
            }
            else
            {
                writeIdx = pendingHead;
                pendingHead = (pendingHead + 1) % pendingWireFlashes.Length;
            }

            pendingWireFlashes[writeIdx] = new PendingWireFlash
            {
                WirePosition = wirePos,
                Color = color,
                Intensity = intensity,
                Range = range,
                Duration = duration,
            };
        }

        void OnProjectileBlastAccepted(Game.AcceptedProjectileBlast blast)
        {
            if (trackedGame == null || !IsEnabled || !combatFx) return;
            if (blast.Generation != trackedGame.Generation || blast.Epoch != trackedGame.WorldEpoch
                || blast.Mid != trackedGame.MatchMid || !ReferenceEquals(blast.WorldIdentity, trackedGame.World))
                return;

            float range = Mathf.Clamp((float)blast.Radius * 3.2f, 28f, 95f);
            EnqueueWireFlash(blast.Point, new Color(1.00f, 0.69f, 0.38f),
                IsUltra ? 5.6f : 3.8f, range, 0.24f);
        }

        void OnCombatImpactAccepted(CombatImpactSoundEvent impact)
        {
            if (trackedGame == null || !IsEnabled || !combatFx) return;
            if (impact.Kind == CombatImpactKind.KillOnly) return;

            bool boom = impact.Kind == CombatImpactKind.Boom;
            EnqueueWireFlash(
                impact.Position,
                boom ? new Color(1.00f, 0.54f, 0.22f) : new Color(1.00f, 0.69f, 0.38f),
                boom ? (IsUltra ? 6.5f : 4.4f) : (IsUltra ? 4.2f : 2.8f),
                boom ? 75f : 42f,
                boom ? 0.32f : 0.18f
            );
        }

        void OnOwnGunCommandAccepted(Game.OwnGunCommandVisual record)
        {
            if (trackedGame == null || !IsEnabled || !combatFx || record == null || !record.Current(trackedGame))
                return;

            EnqueueMuzzle(record.Primary);
            EnqueueMuzzle(record.Secondary);
        }

        void EnqueueMuzzle(OwnGunVisualState.Visual v)
        {
            if (v == null || !v.MayDraw) return;
            Color c = v.Color > 0 ? IntRgb(v.Color) : DefaultThrusterColor;
            EnqueueWireFlash(v.Muzzle, c, IsUltra ? 2.6f : 1.75f, IsUltra ? 22f : 15f, 0.06f);
        }

        void OnDeathBurstAccepted(RemoteShip ship, RemoteSample pose)
        {
            if (trackedGame == null || !IsEnabled || !combatFx || ship == null || pose == null) return;
            if (ship.ScopeGeneration != trackedGame.Generation || ship.ScopeWorldEpoch != trackedGame.WorldEpoch
                || ship.ScopeMid != trackedGame.MatchMid)
                return;

            EnqueueWireFlash(pose.P, new Color(1.00f, 0.56f, 0.20f),
                IsUltra ? 6.8f : 4.5f, 80f, 0.34f);
        }

        Color ResolveOwnEngineColor(Game game)
        {
            if (!game.Ships.TryGetValue(game.You, out RemoteShip own) || own?.Loadout == null)
                return DefaultThrusterColor;

            if (ReferenceEquals(own.Loadout, lastOwnLoadout))
                return cachedOwnEngineColor;

            lastOwnLoadout = own.Loadout;
            cachedOwnEngineColor = DefaultThrusterColor;

            EnsureEnginePalette();
            if (enginePalette != null)
            {
                try
                {
                    int idx = (int?)own.Loadout["eng"] ?? 0;
                    if (idx >= 0 && idx < enginePalette.Length)
                        cachedOwnEngineColor = enginePalette[idx];
                }
                catch (Exception) { }
            }
            return cachedOwnEngineColor;
        }

        static void EnsureEnginePalette()
        {
            if (enginePaletteTried) return;
            enginePaletteTried = true;
            try
            {
                JArray engines = OriginalArt.Catalog?["engines"] as JArray;
                if (engines == null || engines.Count == 0) return;
                var loaded = new Color[engines.Count];
                for (int i = 0; i < engines.Count; i++)
                {
                    string hex = engines[i]?[1]?.Type == JTokenType.String ? (string)engines[i][1] : null;
                    loaded[i] = !string.IsNullOrEmpty(hex) ? OriginalArt.ColorOf(hex) : DefaultThrusterColor;
                }
                enginePalette = loaded;
            }
            catch (Exception)
            {
                enginePalette = null;
            }
        }

        static Vector3 ToUnity(WorldView view, V3 wire) =>
            view != null ? view.Relative(wire) : WorldView.Position(wire);

        static Color IntRgb(int rgb) => new Color(
            ((rgb >> 16) & 255) / 255f,
            ((rgb >> 8) & 255) / 255f,
            (rgb & 255) / 255f,
            1f
        );

        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    }
}
