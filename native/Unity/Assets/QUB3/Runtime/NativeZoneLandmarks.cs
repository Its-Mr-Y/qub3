using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Procedural 3D Zone Landmarks (6 PvE sectors), Flyable 3D Warfront Keeps (crucible),
    // and live 3D World Boss Aura & Phase Shield Shell.
    // All coordinates are authored in right-handed SOURCE space (x, y, z) and mapped to
    // Unity left-handed space via Src(x, y, z) = (x, y, -z) under an origin-tracked root.
    public sealed class NativeZoneLandmarks : MonoBehaviour
    {
        public WorldView View;

        GameObject originRoot;
        GameObject sectorRoot;
        string builtSector = "";
        float animTime;

        readonly List<Mesh> sectorMeshes = new List<Mesh>();
        readonly List<Material> sectorMaterials = new List<Material>();
        readonly List<Spinner> spinners = new List<Spinner>();
        readonly List<Pulser> pulsers = new List<Pulser>();
        readonly List<Floater> floaters = new List<Floater>();
        readonly List<CrucibleObjectiveVisual> crucibleObjectives = new List<CrucibleObjectiveVisual>();
        IDisposable activeMegastructure;
        Action<float> activeMegastructureTick;
        sealed class CachedMegastructure
        {
            public GameObject Holder;
            public IDisposable Instance;
            public Action<float> Tick;
        }

        static readonly string[] PreloadSectors =
        {
            "haven", "quarry", "abyss", "drift", "foundry", "reach", "rim", "crucible", "strike",
        };
        readonly Dictionary<string, CachedMegastructure> cachedMegastructures =
            new Dictionary<string, CachedMegastructure>(StringComparer.Ordinal);
        readonly List<UnityEngine.Object> retainedSectorAssets = new List<UnityEngine.Object>();
        GameObject preloadRoot;
        CachedMegastructure activeEntry;
        int nextMegastructure, nextSectorAsset;
        bool preloading, preloadDisposed;
        string preloadError;
        long preloadInitialBytes;
        long preloadInitialReservedBytes, preloadInitialWorkingSetBytes;
        double preloadStartedAt;
        public bool PreloadReady => preloading && preloadError == null
            && nextMegastructure == PreloadSectors.Length
            && nextSectorAsset == CurrentSectorResources.Names.Count;
        public string PreloadError => preloadError;
        public int PreloadCompleted => nextMegastructure + nextSectorAsset;
        public int PreloadTotal => PreloadSectors.Length + CurrentSectorResources.Names.Count;

#if UNITY_EDITOR
        public int CachedCountForEditorChecks => cachedMegastructures.Count;
        public GameObject ActiveHolderForEditorChecks => activeEntry?.Holder;
        public void AdvancePreloadForEditorChecks() => Update();
        public void ActivateSectorForEditorChecks(string sector) => RebuildSector(sector);
#endif

        public void BeginPreload()
        {
            if (preloading || preloadDisposed) return;
            preloading = true;
            preloadStartedAt = Time.realtimeSinceStartupAsDouble;
            preloadInitialBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            preloadInitialReservedBytes = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong();
            preloadInitialWorkingSetBytes = WorkingSetBytes();
            preloadRoot = new GameObject("QUB3 prepared sector megastructures");
            preloadRoot.transform.SetParent(transform, false);
            preloadRoot.SetActive(false);
        }

        // Work continues on the sign-in/menu screen and behind the first world overlay.
        // Unity mesh, material, shader and GameObject creation must stay on the main thread.
        void Update()
        {
            if (!preloading || preloadError != null || PreloadReady) return;
            try
            {
                if (nextMegastructure < PreloadSectors.Length)
                {
                    if (nextMegastructure == 0)
                    {
                        // Gates, rocks and several other views borrow these source materials.
                        RetainAsset(OriginalArt.Lit);
                        RetainAsset(OriginalArt.Glow);
                    }
                    string sector = PreloadSectors[nextMegastructure];
                    WarmMegastructure(sector);
                    nextMegastructure++;
                }
                else
                {
                    string sector = CurrentSectorResources.Names[nextSectorAsset];
                    NativeApp.ValidatePresentationAssets(sector, RetainAsset);
                    SectorSky.PrewarmAssets(sector, RetainAsset);
                    nextSectorAsset++;
                }
                if (PreloadReady)
                {
                    long bytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - preloadInitialBytes;
                    long reserved = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() - preloadInitialReservedBytes;
                    long workingSet = WorkingSetBytes() - preloadInitialWorkingSetBytes;
                    Debug.Log("Sector preload ready: " + PreloadSectors.Length + " megastructures, "
                        + CurrentSectorResources.Names.Count + " static sector looks in "
                        + (Time.realtimeSinceStartupAsDouble - preloadStartedAt).ToString("F2")
                        + "s; Unity allocated/reserved deltas " + (bytes / 1048576.0).ToString("F1")
                        + "/" + (reserved / 1048576.0).ToString("F1") + " MiB; process working-set delta "
                        + (workingSet / 1048576.0).ToString("F1") + " MiB");
                }
            }
            catch (Exception e)
            {
                preloadError = "Sector art preload failed. Restart or repair the game installation.";
                Debug.LogException(e);
            }
        }

        void RetainAsset(UnityEngine.Object asset)
        {
            if (asset && !retainedSectorAssets.Contains(asset)) retainedSectorAssets.Add(asset);
        }

        static long WorkingSetBytes()
        {
            try
            {
                using (var process = System.Diagnostics.Process.GetCurrentProcess())
                    return process.WorkingSet64;
            }
            catch { return 0; }
        }

        static bool NeedsMegastructure(string sector)
        {
            for (int i = 0; i < PreloadSectors.Length; i++)
                if (PreloadSectors[i] == sector) return true;
            return false;
        }

        void WarmMegastructure(string sector)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            long memoryBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            // A constructor may throw before it returns an IDisposable. Capture the registry
            // beforehand so the exceptional path can release even unattached allocations.
            var beforeMeshes = new HashSet<Mesh>(Resources.FindObjectsOfTypeAll<Mesh>());
            var beforeMaterials = new HashSet<Material>(Resources.FindObjectsOfTypeAll<Material>());
            GameObject holder = null;
            try
            {
                holder = new GameObject("Prepared megastructure " + sector);
                holder.transform.SetParent(preloadRoot.transform, false);
                holder.SetActive(false);
                IDisposable instance;
                Action<float> tick;
                switch (sector)
                {
                    case "haven": { var m = new NativeMegastructureSolaraRelay(holder.transform); instance = m; tick = m.Tick; break; }
                    case "quarry": { var m = new NativeMegastructureHavenSanctuary(holder.transform); instance = m; tick = m.Tick; break; }
                    case "abyss": { var m = new NativeMegastructureHarmonicLure(holder.transform); instance = m; tick = m.Tick; break; }
                    case "drift": { var m = new NativeMegastructureWreckWall(holder.transform); instance = m; tick = m.Tick; break; }
                    case "foundry": { var m = new NativeMegastructureOrbitalSmelter(holder.transform); instance = m; tick = m.Tick; break; }
                    case "reach": { var m = new NativeMegastructurePhantomDrydock(holder.transform); instance = m; tick = m.Tick; break; }
                    case "rim": { var m = new NativeMegastructureSovereignSlab(holder.transform); instance = m; tick = m.Tick; break; }
                    case "crucible": { var m = new NativeMegastructureCrucibleCrown(holder.transform); instance = m; tick = m.Tick; break; }
                    case "strike": { var m = new NativeMegastructureStrikeVault(holder.transform); instance = m; tick = m.Tick; break; }
                    default: throw new ArgumentOutOfRangeException(nameof(sector));
                }
                cachedMegastructures.Add(sector, new CachedMegastructure
                {
                    Holder = holder, Instance = instance, Tick = tick,
                });
                double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                long delta = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() - memoryBefore;
                var filters = holder.GetComponentsInChildren<MeshFilter>(true);
                var renderers = holder.GetComponentsInChildren<Renderer>(true);
                Debug.Log("Prepared " + sector + " megastructure in " + ms.ToString("F1")
                    + " ms; Unity allocated delta " + (delta / 1048576.0).ToString("F1")
                    + " MiB; mesh filters " + filters.Length + ", renderers " + renderers.Length);
            }
            catch
            {
                cachedMegastructures.Remove(sector);
                // Constructors can fail after allocating meshes/materials but before returning
                // an IDisposable. No other Unity callback can run during this synchronous call.
                foreach (var mesh in Resources.FindObjectsOfTypeAll<Mesh>())
                    if (!beforeMeshes.Contains(mesh)) SafeDestroy(mesh);
                foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
                    if (!beforeMaterials.Contains(material)) SafeDestroy(material);
                if (holder) SafeDestroy(holder);
                throw;
            }
        }

        // Boss aura lifecycle (persists across ticks, torn down cleanly on Clear/OnDestroy).
        BossAuraVisual bossAura;
        readonly List<Mesh> bossMeshes = new List<Mesh>();
        readonly List<Material> bossMaterials = new List<Material>();

        static readonly Color ColNeutral = ParseHex("#9aa7c0");
        static readonly Color ColSolaris = ParseHex("#3cf0ff");
        static readonly Color ColObsidian = ParseHex("#ff4db8");
        static readonly Color ColBossGold = ParseHex("#ffd166");
        static readonly Color ColBossCyan = ParseHex("#3cf0ff");
        static readonly Color ColBossCrimson = ParseHex("#ff2a55");
        static readonly Color ColBossMagenta = ParseHex("#ff4db8");

        struct Spinner
        {
            public Transform Target;
            public Vector3 Axis;
            public float DegPerSec;
        }

        struct Pulser
        {
            public Material Mat;
            public Color ColorA;
            public Color ColorB;
            public float Speed;
            public float Phase;
            public bool Blink;
        }

        struct Floater
        {
            public Transform Target;
            public Vector3 BaseLocalPos;
            public float Amplitude;
            public float Speed;
            public float Phase;
            public bool WrapUpward;
        }

        sealed class CrucibleObjectiveVisual
        {
            public string Id;
            public Material RingMat;
            public Material BeaconMat;
            public Transform RingTransform;
            public string Owner = "neutral";
        }

        sealed class BossAuraVisual
        {
            public GameObject Root;
            public GameObject ShieldObj;
            public GameObject EnrageObj;
            public Transform ShieldTransform;
            public Transform EnrageRingA;
            public Transform EnrageRingB;
            public Transform PresenceRing;
            public Material PillarOuterMat;
            public Material PillarCoreMat;
            public Material ShieldMat;
            public Material EnrageMatA;
            public Material EnrageMatB;
            public Material PresenceMat;
        }

        struct CrucibleKeepSpec
        {
            public string Id;
            public Vector3 SrcPos;
            public float CaptureRadius;
            public int Kind; // 0 = Supply Depot, 1 = Orbital Keep, 2 = Grand Keep
        }

        static readonly CrucibleKeepSpec[] CrucibleSpecs =
        {
            new CrucibleKeepSpec { Id = "central_spire", SrcPos = new Vector3(0f, 40f, 0f), CaptureRadius = 160f, Kind = 2 },
            new CrucibleKeepSpec { Id = "north_bastion", SrcPos = new Vector3(0f, 20f, -680f), CaptureRadius = 130f, Kind = 1 },
            new CrucibleKeepSpec { Id = "south_citadel", SrcPos = new Vector3(0f, 20f, 680f), CaptureRadius = 130f, Kind = 1 },
            new CrucibleKeepSpec { Id = "alpha_refinery", SrcPos = new Vector3(-620f, -10f, 0f), CaptureRadius = 100f, Kind = 0 },
            new CrucibleKeepSpec { Id = "beta_relay", SrcPos = new Vector3(620f, -10f, 0f), CaptureRadius = 100f, Kind = 0 },
        };

        public void Tick(Game game, string sector, JObject wvwState, JObject metaEventState, float dt)
        {
            if (game == null || !game.Playing || game.Fatal || View == null)
            {
                if (sectorRoot != null || bossAura != null) Clear();
                return;
            }

            string normalized = NormalizeSector(sector);
            EnsureOriginRoot();
            originRoot.transform.position = View.Relative(new V3(0, 0, 0));

            if (!string.Equals(builtSector, normalized, StringComparison.Ordinal))
            {
                if (NeedsMegastructure(normalized) && !cachedMegastructures.ContainsKey(normalized))
                {
                    ClearSector();
                    return;
                }
                RebuildSector(normalized);
            }

            float step = Mathf.Clamp(dt, 0f, 0.1f);
            animTime += step;

            UpdateAnimations(step);
            if (activeMegastructureTick != null)
                activeMegastructureTick(step);
            if (normalized == "crucible")
                UpdateCrucibleObjectives(wvwState);
            UpdateBossAura(metaEventState, step);
        }

        public void Clear()
        {
            ClearSector();
            ClearBossAura();
            if (originRoot != null)
            {
                SafeDestroy(originRoot);
                originRoot = null;
            }
            builtSector = "";
        }

        public void DisposePreload()
        {
            if (preloadDisposed) return;
            preloadDisposed = true;
            preloading = false;
            Clear();
            foreach (var entry in cachedMegastructures.Values)
            {
                try { entry.Instance?.Dispose(); }
                catch (Exception e) { Debug.LogException(e); }
                if (entry.Holder) SafeDestroy(entry.Holder);
            }
            cachedMegastructures.Clear();
            if (preloadRoot) SafeDestroy(preloadRoot);
            preloadRoot = null;
            retainedSectorAssets.Clear(); // imported Resources are borrowed, never Destroyed here
        }

        void OnDestroy() => DisposePreload();

        static string NormalizeSector(string sector)
        {
            if (string.IsNullOrWhiteSpace(sector)) return "";
            return sector.Trim().ToLowerInvariant();
        }

        void EnsureOriginRoot()
        {
            if (originRoot != null) return;
            originRoot = new GameObject("NativeZoneLandmarksRoot");
            originRoot.transform.SetParent(null, false);
        }

        void ClearSector()
        {
            if (activeEntry != null)
            {
                // Detach before the active sector root is destroyed; the prepared instance
                // remains inactive in the persistent pool through loading and sign-out.
                if (activeEntry.Holder)
                {
                    activeEntry.Holder.SetActive(false);
                    if (!preloadDisposed && preloadRoot)
                        activeEntry.Holder.transform.SetParent(preloadRoot.transform, false);
                    else
                        activeEntry.Holder.transform.SetParent(null, false);
                }
                activeEntry = null;
            }
            else if (activeMegastructure != null)
            {
                activeMegastructure.Dispose();
            }
            activeMegastructure = null;
            activeMegastructureTick = null;

            spinners.Clear();
            pulsers.Clear();
            floaters.Clear();
            crucibleObjectives.Clear();

            if (sectorRoot != null)
            {
                SafeDestroy(sectorRoot);
                sectorRoot = null;
            }
            for (int i = 0; i < sectorMeshes.Count; i++)
                SafeDestroy(sectorMeshes[i]);
            sectorMeshes.Clear();

            for (int i = 0; i < sectorMaterials.Count; i++)
                SafeDestroy(sectorMaterials[i]);
            sectorMaterials.Clear();
            builtSector = "";
        }

        void ActivateCached(string sector)
        {
            if (!cachedMegastructures.TryGetValue(sector, out var entry) || !entry.Holder)
                throw new InvalidOperationException("Required prepared megastructure unavailable: " + sector);
            activeEntry = entry;
            entry.Holder.transform.SetParent(sectorRoot.transform, false);
            entry.Holder.SetActive(true);
            activeMegastructure = entry.Instance;
            activeMegastructureTick = entry.Tick;
        }

        void ClearBossAura()
        {
            if (bossAura != null)
            {
                if (bossAura.Root != null) SafeDestroy(bossAura.Root);
                bossAura = null;
            }
            for (int i = 0; i < bossMeshes.Count; i++)
                SafeDestroy(bossMeshes[i]);
            bossMeshes.Clear();

            for (int i = 0; i < bossMaterials.Count; i++)
                SafeDestroy(bossMaterials[i]);
            bossMaterials.Clear();
        }

        static void SafeDestroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        void RebuildSector(string sector)
        {
            ClearSector();
            if (string.IsNullOrEmpty(sector)) return;

            EnsureOriginRoot();
            sectorRoot = new GameObject("ZoneLandmark_" + sector);
            sectorRoot.transform.SetParent(originRoot.transform, false);
            try
            {
            switch (sector)
            {
                case "haven":
                {
                    ActivateCached(sector);
                    break;
                }
                case "quarry":
                {
                    ActivateCached(sector);
                    break;
                }
                case "abyss":
                {
                    ActivateCached(sector);
                    break;
                }
                case "drift":
                {
                    ActivateCached(sector);
                    break;
                }
                case "foundry":
                {
                    ActivateCached(sector);
                    break;
                }
                case "reach":
                {
                    ActivateCached(sector);
                    break;
                }
                case "rim":
                {
                    ActivateCached(sector);
                    break;
                }
                case "crucible":
                {
                    BuildCrucibleWarfront(sectorRoot.transform);
                    ActivateCached(sector);
                    break;
                }
                case "strike":
                {
                    ActivateCached(sector);
                    break;
                }
            }
            builtSector = sector;
            }
            catch
            {
                ClearSector();
                throw;
            }
        }

        // =====================================================================
        // 1. HAVEN (Solaris Sanctuary) — Solaris Relay Spire at (0, 120, -420)
        // =====================================================================
        void BuildHavenSolarisSpire(Transform parent)
        {
            var anchor = CreateChild(parent, "SolarisRelaySpire", Src(0f, 120f, -420f));

            Material gunmetalMat = MakeLitMaterial(0.72f, 0.34f, sectorMaterials);
            Material goldGlowMat = MakeGlowMaterial(ParseHex("#ffd26a"), sectorMaterials);
            Material cyanGlowMat = MakeGlowMaterial(ParseHex("#3cf0ff"), sectorMaterials);

            Color gunmetal = ParseHex("#2b3546");
            Color gunmetalLight = ParseHex("#46556c");
            Color goldTrim = ParseHex("#d4a44a");

            // Central sleek gunmetal spire + needle + structural collars
            var spireMb = new MeshBuilder();
            spireMb.AddCylinder(new Vector3(0f, -210f, 0f), new Vector3(0f, -110f, 0f), 46f, 34f, 8, gunmetal, true);
            spireMb.AddCylinder(new Vector3(0f, -110f, 0f), new Vector3(0f, 85f, 0f), 32f, 16f, 8, gunmetalLight, true);
            spireMb.AddCylinder(new Vector3(0f, 85f, 0f), new Vector3(0f, 235f, 0f), 14f, 3f, 8, gunmetal, true);
            // Structural collar bands
            spireMb.AddTorusArc(new Vector3(0f, -60f, 0f), Vector3.up, Vector3.right, 38f, 4.5f, 0f, Mathf.PI * 2f, 24, 8, goldTrim);
            spireMb.AddTorusArc(new Vector3(0f, 35f, 0f), Vector3.up, Vector3.right, 28f, 4f, 0f, Mathf.PI * 2f, 24, 8, goldTrim);
            spireMb.AddTorusArc(new Vector3(0f, 120f, 0f), Vector3.up, Vector3.right, 19f, 3f, 0f, Mathf.PI * 2f, 20, 8, goldTrim);
            // 4 sunlit beacon pillars flanking the spire base
            for (int i = 0; i < 4; i++)
            {
                float ang = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Vector3 basePos = new Vector3(Mathf.Cos(ang) * 78f, -165f, Mathf.Sin(ang) * 78f);
                Vector3 topPos = new Vector3(Mathf.Cos(ang) * 66f, 15f, Mathf.Sin(ang) * 66f);
                spireMb.AddCylinder(basePos, topPos, 8.5f, 4.5f, 6, gunmetal, true);
                spireMb.AddCylinder(new Vector3(0f, -95f, 0f), (basePos + topPos) * 0.5f, 4f, 3f, 6, gunmetalLight, false);
            }
            SpawnMesh(anchor.transform, "SpireBody", spireMb, gunmetalMat, sectorMeshes);

            // Warm sunlit beacon pillar tips + crown spire glow
            var beaconMb = new MeshBuilder();
            beaconMb.AddSphere(new Vector3(0f, 242f, 0f), 11f, 10, 14, Color.white);
            beaconMb.AddCylinder(new Vector3(0f, -195f, 0f), new Vector3(0f, 230f, 0f), 2.5f, 2.5f, 6, ParseHex("#fff0b8"), false);
            for (int i = 0; i < 4; i++)
            {
                float ang = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Vector3 topPos = new Vector3(Mathf.Cos(ang) * 66f, 22f, Mathf.Sin(ang) * 66f);
                beaconMb.AddSphere(topPos, 7.5f, 8, 12, Color.white);
                beaconMb.AddCylinder(topPos, topPos + new Vector3(0f, 65f, 0f), 2.4f, 0.8f, 6, ParseHex("#ffdf8a"), false);
            }
            SpawnMesh(anchor.transform, "SunlitBeacons", beaconMb, goldGlowMat, sectorMeshes);
            pulsers.Add(new Pulser
            {
                Mat = goldGlowMat,
                ColorA = ParseHex("#ffb84d"),
                ColorB = ParseHex("#fff0a8"),
                Speed = 1.6f,
                Phase = 0f
            });

            // 3 slowly counter-rotating golden-cyan solar collector rings (r = 120m, 165m, 210m)
            float[] radii = { 120f, 165f, 210f };
            float[] speeds = { 5.5f, -3.8f, 2.4f };
            Vector3[] tilts =
            {
                new Vector3(14f, 0f, 8f),
                new Vector3(-18f, 0f, 12f),
                new Vector3(10f, 0f, -16f)
            };
            for (int r = 0; r < radii.Length; r++)
            {
                var ringPivot = CreateChild(anchor.transform, "SolarRing_" + r, new Vector3(0f, -10f + r * 18f, 0f));
                ringPivot.transform.localRotation = Quaternion.Euler(tilts[r]);

                var ringHull = new MeshBuilder();
                ringHull.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, radii[r], 4.2f, 0f, Mathf.PI * 2f, 44, 8, goldTrim);
                int finCount = 8 + r * 4;
                for (int f = 0; f < finCount; f++)
                {
                    float a = f * (Mathf.PI * 2f / finCount);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 finCenter = dir * (radii[r] + 10f);
                    Quaternion finRot = Quaternion.LookRotation(dir, Vector3.up);
                    ringHull.AddBox(finCenter, new Vector3(5f, 2.5f, 18f), finRot, gunmetalLight);
                }
                SpawnMesh(ringPivot.transform, "CollectorFrame", ringHull, gunmetalMat, sectorMeshes);

                var ringGlow = new MeshBuilder();
                Color bandCol = (r % 2 == 0) ? ParseHex("#ffd26a") : ParseHex("#3cf0ff");
                ringGlow.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, radii[r] - 5.5f, 1.8f, 0f, Mathf.PI * 2f, 44, 6, bandCol);
                SpawnMesh(ringPivot.transform, "CollectorGlow", ringGlow, MakeGlowMaterial(Color.white, sectorMaterials), sectorMeshes);

                spinners.Add(new Spinner { Target = ringPivot.transform, Axis = Vector3.up, DegPerSec = speeds[r] });
            }

            // 3 glowing cyan slipstream boost rings spaced along the approach
            Vector3[] approachPositions =
            {
                Src(0f, 35f, -150f),
                Src(0f, 65f, -235f),
                Src(0f, 95f, -320f)
            };
            for (int i = 0; i < approachPositions.Length; i++)
            {
                var gate = CreateChild(parent, "SlipstreamRing_" + i, approachPositions[i]);
                var gateMb = new MeshBuilder();
                // Face along Z axis (approach lane)
                gateMb.AddTorusArc(Vector3.zero, Vector3.forward, Vector3.right, 34f, 2.4f, 0f, Mathf.PI * 2f, 32, 8, Color.white);
                gateMb.AddTorusArc(Vector3.zero, Vector3.forward, Vector3.right, 39f, 1.2f, 0f, Mathf.PI * 2f, 32, 6, ParseHex("#8cf8ff"));
                Material ringMat = MakeGlowMaterial(ParseHex("#3cf0ff"), sectorMaterials);
                SpawnMesh(gate.transform, "BoostRingMesh", gateMb, ringMat, sectorMeshes);
                spinners.Add(new Spinner { Target = gate.transform, Axis = Vector3.forward, DegPerSec = (i % 2 == 0 ? 18f : -18f) });
                pulsers.Add(new Pulser
                {
                    Mat = ringMat,
                    ColorA = ParseHex("#1cc8e8"),
                    ColorB = ParseHex("#a6ffff"),
                    Speed = 2.6f,
                    Phase = i * 1.1f
                });
            }
        }

        // =====================================================================
        // 2. ABYSS (Velvet Biolume Lagoon) — Bioluminescent Spore Reefs
        // =====================================================================
        void BuildAbyssSporeReefs(Transform parent)
        {
            var anchor = CreateChild(parent, "BiolumeSporeReefs", Src(0f, -40f, -360f));

            Material crystalMat = MakeLitMaterial(0.28f, 0.25f, sectorMaterials);
            Material magentaGlowMat = MakeGlowMaterial(ParseHex("#ff4db8"), sectorMaterials);
            Material orchidGlowMat = MakeGlowMaterial(ParseHex("#c46ee8"), sectorMaterials);
            Material cyanMoteMat = MakeGlowMaterial(ParseHex("#4cf5ff"), sectorMaterials);

            Color crystalDeep = ParseHex("#1e1638");
            Color crystalMid = ParseHex("#3a2468");

            // 5 towering curved organic-crystal spires arranged around (0, -40, -360)
            Vector3[] spireBases =
            {
                new Vector3(0f, -120f, 0f),
                new Vector3(-135f, -140f, 55f),
                new Vector3(140f, -135f, 40f),
                new Vector3(-85f, -130f, -115f),
                new Vector3(95f, -125f, -105f),
            };
            float[] spireHeights = { 320f, 260f, 275f, 240f, 250f };
            float[] spireRadii = { 26f, 20f, 22f, 18f, 19f };

            var crystalMb = new MeshBuilder();
            var magentaSporeMb = new MeshBuilder();
            var orchidSporeMb = new MeshBuilder();

            for (int s = 0; s < 5; s++)
            {
                Vector3 b = spireBases[s];
                float h = spireHeights[s];
                float baseR = spireRadii[s];
                Vector3 leanDir = s == 0 ? new Vector3(0.18f, 0f, -0.1f) : (-new Vector3(b.x, 0f, b.z).normalized);

                int segs = 7;
                Vector3 prev = b;
                float prevR = baseR;
                for (int k = 1; k <= segs; k++)
                {
                    float t = (float)k / segs;
                    float curve = Mathf.Sin(t * Mathf.PI * 0.85f) * (s == 0 ? 32f : 48f);
                    Vector3 next = b + new Vector3(leanDir.x * curve, h * t, leanDir.z * curve);
                    float nextR = Mathf.Lerp(baseR, 3.2f, Mathf.Pow(t, 0.85f));
                    Color segCol = Color.Lerp(crystalDeep, crystalMid, t);
                    crystalMb.AddCylinder(prev, next, prevR, nextR, 7, segCol, k == segs);

                    // Attach glowing spore globes along upper segments
                    if (k == 4 || k == 6)
                    {
                        float sideAng = s * 1.4f + k * 2.1f;
                        Vector3 offset = new Vector3(Mathf.Cos(sideAng), 0.15f, Mathf.Sin(sideAng)) * (nextR + 9f);
                        var targetMb = ((s + k) % 2 == 0) ? magentaSporeMb : orchidSporeMb;
                        targetMb.AddSphere(next + offset, 9.5f + (s == 0 ? 3f : 0f), 8, 12, Color.white);
                    }
                    prev = next;
                    prevR = nextR;
                }
                // Crown spore globe at spire tip
                (s % 2 == 0 ? magentaSporeMb : orchidSporeMb).AddSphere(prev + new Vector3(0f, 12f, 0f), s == 0 ? 18f : 13f, 10, 14, Color.white);
            }

            SpawnMesh(anchor.transform, "CrystalSpires", crystalMb, crystalMat, sectorMeshes);
            SpawnMesh(anchor.transform, "MagentaSpores", magentaSporeMb, magentaGlowMat, sectorMeshes);
            SpawnMesh(anchor.transform, "OrchidSpores", orchidSporeMb, orchidGlowMat, sectorMeshes);

            pulsers.Add(new Pulser
            {
                Mat = magentaGlowMat,
                ColorA = ParseHex("#b82284"),
                ColorB = ParseHex("#ff66c8"),
                Speed = 1.8f,
                Phase = 0f
            });
            pulsers.Add(new Pulser
            {
                Mat = orchidGlowMat,
                ColorA = ParseHex("#7b3cb0"),
                ColorB = ParseHex("#df9eff"),
                Speed = 1.4f,
                Phase = 1.7f
            });

            // Floating cyan biolume motes drifting gently upward (3 grouped layers for low draw calls)
            for (int g = 0; g < 3; g++)
            {
                var moteGroup = CreateChild(anchor.transform, "BiolumeMotes_" + g, Vector3.zero);
                var moteMb = new MeshBuilder();
                for (int m = 0; m < 10; m++)
                {
                    int idx = g * 10 + m;
                    float a = idx * 2.399963f; // golden angle
                    float rad = 35f + (idx % 7) * 28f;
                    float y = -80f + ((idx * 37) % 260);
                    float sz = 2.6f + (idx % 3) * 1.2f;
                    moteMb.AddSphere(new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad), sz, 5, 7, Color.white);
                }
                SpawnMesh(moteGroup.transform, "MoteMesh", moteMb, cyanMoteMat, sectorMeshes);
                floaters.Add(new Floater
                {
                    Target = moteGroup.transform,
                    BaseLocalPos = Vector3.zero,
                    Amplitude = 120f,
                    Speed = 0.08f + g * 0.025f,
                    Phase = g * 0.33f,
                    WrapUpward = true
                });
            }
        }

        // =====================================================================
        // 3. DRIFT (Scavenger Scrapyard) — Broken Colony Salvage Halo at (0, 80, -450)
        // =====================================================================
        void BuildDriftSalvageHalo(Transform parent)
        {
            var anchor = CreateChild(parent, "SalvageHaloAnchor", Src(0f, 80f, -450f));
            var ringRotator = CreateChild(anchor.transform, "SalvageHaloRing", Vector3.zero);
            ringRotator.transform.localRotation = Quaternion.Euler(16f, 0f, -11f);

            Material hullMat = MakeLitMaterial(0.65f, 0.52f, sectorMaterials);
            Material amberBeaconMatA = MakeGlowMaterial(ParseHex("#ffb85c"), sectorMaterials);
            Material amberBeaconMatB = MakeGlowMaterial(ParseHex("#ffb85c"), sectorMaterials);
            Material tetherMat = MakeGlowMaterial(ParseHex("#6ce8ff"), sectorMaterials);

            Color rustDark = ParseHex("#3a322e");
            Color plateSteel = ParseHex("#545b66");
            Color industrialWarn = ParseHex("#8f6234");

            // Central salvage core hub
            var coreMb = new MeshBuilder();
            coreMb.AddCylinder(new Vector3(0f, -42f, 0f), new Vector3(0f, 42f, 0f), 26f, 22f, 8, plateSteel, true);
            coreMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 34f, 5f, 0f, Mathf.PI * 2f, 20, 8, industrialWarn);
            SpawnMesh(ringRotator.transform, "SalvageCore", coreMb, hullMat, sectorMeshes);

            // 6 fragmented rotating hull-plate arcs (r = 260m) + hazard beacons + magnetic tether beams
            const float HaloR = 260f;
            var arcsMb = new MeshBuilder();
            var beaconsAMb = new MeshBuilder();
            var beaconsBMb = new MeshBuilder();
            var tethersMb = new MeshBuilder();

            for (int i = 0; i < 6; i++)
            {
                float startDeg = i * 60f + 7f;
                float endDeg = startDeg + 42f + (i % 2) * 5f;
                float startRad = startDeg * Mathf.Deg2Rad;
                float endRad = endDeg * Mathf.Deg2Rad;
                float midRad = (startRad + endRad) * 0.5f;
                float yOffset = ((i % 3) - 1) * 14f;

                Vector3 arcCenter = new Vector3(0f, yOffset, 0f);
                // Main thick hull-plate arc
                arcsMb.AddTorusArc(arcCenter, Vector3.up, Vector3.right, HaloR, 14f, startRad, endRad, 12, 6, (i % 2 == 0) ? plateSteel : rustDark);
                // Secondary inner girder rib
                arcsMb.AddTorusArc(arcCenter, Vector3.up, Vector3.right, HaloR - 20f, 4.5f, startRad + 0.05f, endRad - 0.05f, 10, 6, industrialWarn);

                // Blinking amber hazard beacons at both broken tips of each arc
                Vector3 tipA = new Vector3(Mathf.Cos(startRad) * HaloR, yOffset + 15f, Mathf.Sin(startRad) * HaloR);
                Vector3 tipB = new Vector3(Mathf.Cos(endRad) * HaloR, yOffset - 15f, Mathf.Sin(endRad) * HaloR);
                (i % 2 == 0 ? beaconsAMb : beaconsBMb).AddSphere(tipA, 7.5f, 7, 10, Color.white);
                (i % 2 == 0 ? beaconsBMb : beaconsAMb).AddSphere(tipB, 7.5f, 7, 10, Color.white);

                // Magnetic tether beam linking central salvage core to each hull arc
                Vector3 midPt = new Vector3(Mathf.Cos(midRad) * (HaloR - 18f), yOffset, Mathf.Sin(midRad) * (HaloR - 18f));
                Vector3 corePt = new Vector3(Mathf.Cos(midRad) * 28f, yOffset * 0.25f, Mathf.Sin(midRad) * 28f);
                tethersMb.AddCylinder(corePt, midPt, 2.2f, 2.2f, 6, Color.white, false);
            }

            SpawnMesh(ringRotator.transform, "HullPlateArcs", arcsMb, hullMat, sectorMeshes);
            SpawnMesh(ringRotator.transform, "HazardBeaconsA", beaconsAMb, amberBeaconMatA, sectorMeshes);
            SpawnMesh(ringRotator.transform, "HazardBeaconsB", beaconsBMb, amberBeaconMatB, sectorMeshes);
            SpawnMesh(ringRotator.transform, "MagneticTethers", tethersMb, tetherMat, sectorMeshes);

            spinners.Add(new Spinner { Target = ringRotator.transform, Axis = Vector3.up, DegPerSec = 2.6f });
            pulsers.Add(new Pulser
            {
                Mat = amberBeaconMatA,
                ColorA = ParseHex("#3a2208"),
                ColorB = ParseHex("#ffb85c"),
                Speed = 3.2f,
                Phase = 0f,
                Blink = true
            });
            pulsers.Add(new Pulser
            {
                Mat = amberBeaconMatB,
                ColorA = ParseHex("#3a2208"),
                ColorB = ParseHex("#ffb85c"),
                Speed = 3.2f,
                Phase = Mathf.PI,
                Blink = true
            });
            pulsers.Add(new Pulser
            {
                Mat = tetherMat,
                ColorA = ParseHex("#2ea8cc"),
                ColorB = ParseHex("#b8fbff"),
                Speed = 2.1f,
                Phase = 0.5f
            });
        }

        // =====================================================================
        // 4. FOUNDRY (Volcanic Ore Forge) — Orbital Smelter Forge at (0, 60, -440)
        // =====================================================================
        void BuildFoundrySmelterForge(Transform parent)
        {
            var anchor = CreateChild(parent, "OrbitalSmelterForge", Src(0f, 60f, -440f));

            Material forgeMetalMat = MakeLitMaterial(0.76f, 0.42f, sectorMaterials);
            Material magmaMat = MakeGlowMaterial(ParseHex("#ff6a22"), sectorMaterials);
            Material ventGlowMat = MakeGlowMaterial(ParseHex("#ff9638"), sectorMaterials);

            Color copperDark = ParseHex("#4a281d");
            Color moltenCopper = ParseHex("#9e4e2a");
            Color slagIron = ParseHex("#2b2628");

            // Pulsing molten-orange magma core sphere (#ff6a22)
            var coreMb = new MeshBuilder();
            coreMb.AddSphere(Vector3.zero, 74f, 14, 20, Color.white);
            SpawnMesh(anchor.transform, "MagmaCore", coreMb, magmaMat, sectorMeshes);
            pulsers.Add(new Pulser
            {
                Mat = magmaMat,
                ColorA = ParseHex("#cc3b0e"),
                ColorB = ParseHex("#ff8b38"),
                Speed = 2.2f,
                Phase = 0f
            });

            // Twin counter-rotating molten-copper furnace rings (r = 220m)
            for (int r = 0; r < 2; r++)
            {
                var ringPivot = CreateChild(anchor.transform, "FurnaceRing_" + r, Vector3.zero);
                ringPivot.transform.localRotation = r == 0
                    ? Quaternion.Euler(26f, 0f, 18f)
                    : Quaternion.Euler(-28f, 0f, -22f);

                var ringMb = new MeshBuilder();
                ringMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 220f, 13f, 0f, Mathf.PI * 2f, 44, 8, moltenCopper);
                ringMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 196f, 5f, 0f, Mathf.PI * 2f, 40, 6, copperDark);
                // 8 heavy radiator teeth around each furnace ring
                for (int k = 0; k < 8; k++)
                {
                    float a = k * (Mathf.PI * 2f / 8f);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    ringMb.AddBox(dir * 238f, new Vector3(14f, 22f, 26f), Quaternion.LookRotation(dir, Vector3.up), slagIron);
                }
                SpawnMesh(ringPivot.transform, "FurnaceRingMesh", ringMb, forgeMetalMat, sectorMeshes);

                var ringHeatMb = new MeshBuilder();
                ringHeatMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 208f, 3.2f, 0f, Mathf.PI * 2f, 44, 6, ParseHex("#ff6a22"));
                SpawnMesh(ringPivot.transform, "FurnaceHeatBand", ringHeatMb, ventGlowMat, sectorMeshes);

                spinners.Add(new Spinner { Target = ringPivot.transform, Axis = Vector3.up, DegPerSec = (r == 0 ? 4.8f : -4.2f) });
            }

            // 4 glowing slag-vent chimneys framing the forge
            var chimneyMb = new MeshBuilder();
            var chimneyGlowMb = new MeshBuilder();
            for (int c = 0; c < 4; c++)
            {
                float a = c * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 basePt = dir * 135f + new Vector3(0f, -120f, 0f);
                Vector3 topPt = dir * 155f + new Vector3(0f, 115f, 0f);
                chimneyMb.AddCylinder(basePt, topPt, 18f, 11f, 8, slagIron, true);
                chimneyMb.AddCylinder(dir * 80f, (basePt + topPt) * 0.5f, 7f, 6f, 6, copperDark, false);
                chimneyGlowMb.AddSphere(topPt + new Vector3(0f, 10f, 0f), 12f, 8, 12, Color.white);
                chimneyGlowMb.AddCylinder(topPt + new Vector3(0f, 6f, 0f), topPt + new Vector3(0f, 65f, 0f), 8f, 1.8f, 7, ParseHex("#ff7b29"), false);
            }
            SpawnMesh(anchor.transform, "SlagVentChimneys", chimneyMb, forgeMetalMat, sectorMeshes);
            SpawnMesh(anchor.transform, "SlagVentExhausts", chimneyGlowMb, ventGlowMat, sectorMeshes);

            pulsers.Add(new Pulser
            {
                Mat = ventGlowMat,
                ColorA = ParseHex("#d44914"),
                ColorB = ParseHex("#ffad42"),
                Speed = 2.8f,
                Phase = 0.8f
            });
        }

        // =====================================================================
        // 5. REACH (Shattered Capital Graveyard) — Dreadnought Ribcage at (0, 50, -460)
        // =====================================================================
        void BuildReachDreadnoughtRibcage(Transform parent)
        {
            var anchor = CreateChild(parent, "DreadnoughtRibcage", Src(0f, 50f, -460f));
            anchor.transform.localRotation = Quaternion.Euler(8f, 22f, -12f);

            Material wreckMat = MakeLitMaterial(0.58f, 0.56f, sectorMaterials);
            Material ghostGlowMat = MakeGlowMaterial(ParseHex("#3cf0c5"), sectorMaterials);

            Color hullSlate = ParseHex("#27333d");
            Color hullArmor = ParseHex("#3a4a56");
            Color ribTeal = ParseHex("#3cf0c5");

            // Colossal broken capital-ship spine (600m long along local X) + armored ribs
            var wreckMb = new MeshBuilder();
            var ribGlowMb = new MeshBuilder();

            // Main fractured keel spine (-300m to +300m, split with a blast gap near +60m)
            wreckMb.AddBox(new Vector3(-135f, -12f, 0f), new Vector3(330f, 24f, 28f), Quaternion.identity, hullSlate);
            wreckMb.AddBox(new Vector3(185f, -4f, 10f), new Vector3(230f, 20f, 24f), Quaternion.Euler(0f, -6f, 7f), hullSlate);

            // 8 colossal curved rib arches along the 600m spine
            float[] ribXs = { -250f, -185f, -120f, -55f, 10f, 110f, 175f, 240f };
            for (int i = 0; i < ribXs.Length; i++)
            {
                float rx = ribXs[i];
                float span = 125f - Mathf.Abs(rx) * 0.16f;
                float archH = 110f - Mathf.Abs(rx) * 0.12f;
                Vector3 ribBase = new Vector3(rx, -10f, rx > 60f ? 8f : 0f);
                // Left and right arching ribs
                wreckMb.AddRibArch(ribBase, Vector3.forward, Vector3.up, Vector3.right, span, archH, 8.5f, 10, hullArmor);
                wreckMb.AddRibArch(ribBase, -Vector3.forward, Vector3.up, Vector3.right, span, archH, 8.5f, 10, hullArmor);
                // Glowing emerald-teal inner rib conduits
                ribGlowMb.AddRibArch(ribBase + new Vector3(0f, 4f, 0f), Vector3.forward, Vector3.up, Vector3.right, span - 10f, archH - 8f, 2.4f, 10, ribTeal);
                ribGlowMb.AddRibArch(ribBase + new Vector3(0f, 4f, 0f), -Vector3.forward, Vector3.up, Vector3.right, span - 10f, archH - 8f, 2.4f, 10, ribTeal);
            }

            SpawnMesh(anchor.transform, "DreadnoughtSpineAndRibs", wreckMb, wreckMat, sectorMeshes);
            SpawnMesh(anchor.transform, "EmeraldRibGlow", ribGlowMb, ghostGlowMat, sectorMeshes);

            // Tilted broken prow sections drifting off-axis
            Vector3[] prowOffsets =
            {
                new Vector3(355f, 38f, -45f),
                new Vector3(-345f, -32f, 52f)
            };
            Vector3[] prowEulers =
            {
                new Vector3(18f, -24f, 22f),
                new Vector3(-14f, 19f, -26f)
            };
            for (int p = 0; p < 2; p++)
            {
                var prowObj = CreateChild(anchor.transform, "BrokenProw_" + p, prowOffsets[p]);
                prowObj.transform.localRotation = Quaternion.Euler(prowEulers[p]);
                var prowMb = new MeshBuilder();
                prowMb.AddBox(Vector3.zero, new Vector3(95f, 42f, 58f), Quaternion.identity, hullArmor);
                prowMb.AddBox(new Vector3(48f, -6f, 0f), new Vector3(55f, 26f, 36f), Quaternion.Euler(0f, 0f, -12f), hullSlate);
                SpawnMesh(prowObj.transform, "ProwHull", prowMb, wreckMat, sectorMeshes);
                floaters.Add(new Floater
                {
                    Target = prowObj.transform,
                    BaseLocalPos = prowOffsets[p],
                    Amplitude = 8f,
                    Speed = 0.45f + p * 0.15f,
                    Phase = p * 2.1f
                });
            }

            // Eerie drifting ghost-signal beacon pylons
            Vector3[] pylonOffsets =
            {
                new Vector3(-160f, 95f, -135f),
                new Vector3(40f, 115f, 140f),
                new Vector3(210f, -85f, -110f),
                new Vector3(-60f, -95f, 125f)
            };
            for (int k = 0; k < pylonOffsets.Length; k++)
            {
                var pylon = CreateChild(anchor.transform, "GhostBeacon_" + k, pylonOffsets[k]);
                var pHull = new MeshBuilder();
                pHull.AddCylinder(new Vector3(0f, -28f, 0f), new Vector3(0f, 28f, 0f), 4.5f, 2.2f, 6, hullSlate, true);
                SpawnMesh(pylon.transform, "PylonBody", pHull, wreckMat, sectorMeshes);

                var pGlow = new MeshBuilder();
                pGlow.AddSphere(new Vector3(0f, 34f, 0f), 6.5f, 8, 10, ribTeal);
                pGlow.AddTorusArc(new Vector3(0f, 34f, 0f), Vector3.up, Vector3.right, 14f, 1.4f, 0f, Mathf.PI * 2f, 18, 6, ribTeal);
                SpawnMesh(pylon.transform, "PylonSignal", pGlow, ghostGlowMat, sectorMeshes);

                floaters.Add(new Floater
                {
                    Target = pylon.transform,
                    BaseLocalPos = pylonOffsets[k],
                    Amplitude = 12f,
                    Speed = 0.7f + k * 0.12f,
                    Phase = k * 1.4f
                });
            }

            pulsers.Add(new Pulser
            {
                Mat = ghostGlowMat,
                ColorA = ParseHex("#168f78"),
                ColorB = ParseHex("#6bffdc"),
                Speed = 1.9f,
                Phase = 0f
            });
        }

        // =====================================================================
        // 6. RIM (Crimson Singularity Frontier) — Singularity Monolith at (0, 90, -480)
        // =====================================================================
        void BuildRimSingularityMonolith(Transform parent)
        {
            var anchor = CreateChild(parent, "CrimsonSingularity", Src(0f, 90f, -480f));

            Material obsidianMat = MakeLitMaterial(0.82f, 0.22f, sectorMaterials);
            Material horizonMat = MakeGlowMaterial(ParseHex("#1a040c"), sectorMaterials);
            Material crimsonHaloMat = MakeGlowMaterial(ParseHex("#ff2a55"), sectorMaterials);
            Material violetHaloMat = MakeGlowMaterial(ParseHex("#8c52ff"), sectorMaterials);

            Color obsidianDark = ParseHex("#14101a");
            Color obsidianEdge = ParseHex("#2a182e");

            // Dark obsidian-crimson event-horizon core
            var coreMb = new MeshBuilder();
            coreMb.AddSphere(Vector3.zero, 64f, 14, 20, Color.white);
            SpawnMesh(anchor.transform, "EventHorizonCore", coreMb, horizonMat, sectorMeshes);

            // Inner crimson rim halo + outer violet accretion disc
            var haloA = CreateChild(anchor.transform, "AccretionHaloCrimson", Vector3.zero);
            haloA.transform.localRotation = Quaternion.Euler(22f, 0f, 14f);
            var haloAMb = new MeshBuilder();
            haloAMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 108f, 9f, 0f, Mathf.PI * 2f, 48, 8, Color.white);
            haloAMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 138f, 4.5f, 0f, Mathf.PI * 2f, 48, 6, ParseHex("#ff5c82"));
            SpawnMesh(haloA.transform, "CrimsonDisc", haloAMb, crimsonHaloMat, sectorMeshes);
            spinners.Add(new Spinner { Target = haloA.transform, Axis = Vector3.up, DegPerSec = 9.5f });

            var haloB = CreateChild(anchor.transform, "AccretionHaloViolet", Vector3.zero);
            haloB.transform.localRotation = Quaternion.Euler(-24f, 0f, -18f);
            var haloBMb = new MeshBuilder();
            haloBMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 178f, 7f, 0f, Mathf.PI * 2f, 52, 8, Color.white);
            haloBMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 212f, 3.2f, 0f, Mathf.PI * 2f, 52, 6, ParseHex("#b388ff"));
            SpawnMesh(haloB.transform, "VioletDisc", haloBMb, violetHaloMat, sectorMeshes);
            spinners.Add(new Spinner { Target = haloB.transform, Axis = Vector3.up, DegPerSec = -6.2f });

            pulsers.Add(new Pulser
            {
                Mat = crimsonHaloMat,
                ColorA = ParseHex("#c4143c"),
                ColorB = ParseHex("#ff4d73"),
                Speed = 2.4f,
                Phase = 0f
            });
            pulsers.Add(new Pulser
            {
                Mat = violetHaloMat,
                ColorA = ParseHex("#5c2ec4"),
                ColorB = ParseHex("#a878ff"),
                Speed = 1.7f,
                Phase = 1.3f
            });

            // 6 slowly orbiting monolith obelisks
            var orbitRing = CreateChild(anchor.transform, "MonolithOrbitRing", Vector3.zero);
            orbitRing.transform.localRotation = Quaternion.Euler(8f, 0f, -6f);
            var obeliskHullMb = new MeshBuilder();
            var obeliskGlowMb = new MeshBuilder();

            for (int i = 0; i < 6; i++)
            {
                float a = i * (Mathf.PI * 2f / 6f);
                float orbitR = 245f;
                float yOff = (i % 2 == 0 ? 22f : -22f);
                Vector3 pos = new Vector3(Mathf.Cos(a) * orbitR, yOff, Mathf.Sin(a) * orbitR);
                Quaternion rot = Quaternion.LookRotation(-new Vector3(pos.x, 0f, pos.z).normalized, Vector3.up);

                obeliskHullMb.AddBox(pos, new Vector3(18f, 118f, 14f), rot, obsidianDark);
                obeliskHullMb.AddCylinder(pos + new Vector3(0f, 59f, 0f), pos + new Vector3(0f, 82f, 0f), 10f, 1.5f, 4, obsidianEdge, true);
                obeliskHullMb.AddCylinder(pos + new Vector3(0f, -59f, 0f), pos + new Vector3(0f, -82f, 0f), 10f, 1.5f, 4, obsidianEdge, true);

                // Glowing crimson rune strip facing the singularity
                Vector3 inward = -new Vector3(pos.x, 0f, pos.z).normalized;
                obeliskGlowMb.AddBox(pos + inward * 7.8f, new Vector3(3.6f, 86f, 1.6f), rot, Color.white);
            }
            SpawnMesh(orbitRing.transform, "ObsidianObelisks", obeliskHullMb, obsidianMat, sectorMeshes);
            SpawnMesh(orbitRing.transform, "ObeliskRunes", obeliskGlowMb, crimsonHaloMat, sectorMeshes);
            spinners.Add(new Spinner { Target = orbitRing.transform, Axis = Vector3.up, DegPerSec = 3.2f });
        }

        // =====================================================================
        // 7. CRUCIBLE (The Crucible Warfront) — 5 Physical Orbital Keeps & Depots
        // =====================================================================
        void BuildCrucibleWarfront(Transform parent)
        {
            Material hullMat = MakeLitMaterial(0.68f, 0.36f, sectorMaterials);
            Color keepDark = ParseHex("#242c3b");
            Color keepTrim = ParseHex("#3d4a60");

            for (int i = 0; i < CrucibleSpecs.Length; i++)
            {
                var spec = CrucibleSpecs[i];
                var keepRoot = CreateChild(parent, "Crucible_" + spec.Id, Src(spec.SrcPos.x, spec.SrcPos.y, spec.SrcPos.z));

                float towerH = spec.Kind == 2 ? 150f : spec.Kind == 1 ? 105f : 70f;
                float towerR = spec.Kind == 2 ? 28f : spec.Kind == 1 ? 20f : 14f;

                // Architectural Keep / Supply Depot hull
                var hullMb = new MeshBuilder();
                hullMb.AddCylinder(new Vector3(0f, -towerH * 0.55f, 0f), new Vector3(0f, towerH * 0.45f, 0f), towerR * 1.15f, towerR * 0.72f, 8, keepDark, true);
                hullMb.AddCylinder(new Vector3(0f, towerH * 0.45f, 0f), new Vector3(0f, towerH * 0.9f, 0f), towerR * 0.55f, 3.5f, 8, keepTrim, true);
                hullMb.AddTorusArc(new Vector3(0f, -towerH * 0.1f, 0f), Vector3.up, Vector3.right, towerR * 1.55f, 5.5f, 0f, Mathf.PI * 2f, 24, 8, keepTrim);

                // Bastion wings (4 for Grand Keep, 3 for Orbital Keep, 2 for Supply Depot)
                int wings = spec.Kind == 2 ? 4 : spec.Kind == 1 ? 3 : 2;
                for (int w = 0; w < wings; w++)
                {
                    float a = w * (Mathf.PI * 2f / wings);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 wingPos = dir * (towerR * 1.9f);
                    Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                    hullMb.AddBox(wingPos, new Vector3(12f, towerH * 0.45f, 22f), rot, keepDark);
                    hullMb.AddCylinder(Vector3.zero, wingPos, 4.5f, 4.5f, 6, keepTrim, false);
                }
                SpawnMesh(keepRoot.transform, "KeepHull", hullMb, hullMat, sectorMeshes);

                // Dynamic faction-tinted capture ring + beacon spire
                Material ringMat = MakeGlowMaterial(ColNeutral, sectorMaterials);
                Material beaconMat = MakeGlowMaterial(ColNeutral, sectorMaterials);

                var ringHolder = CreateChild(keepRoot.transform, "CaptureRing", Vector3.zero);
                var ringMb = new MeshBuilder();
                ringMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, spec.CaptureRadius, 3.2f, 0f, Mathf.PI * 2f, 56, 8, Color.white);
                ringMb.AddTorusArc(new Vector3(0f, 8f, 0f), Vector3.up, Vector3.right, spec.CaptureRadius - 4f, 1.4f, 0f, Mathf.PI * 2f, 56, 6, Color.white);
                SpawnMesh(ringHolder.transform, "CaptureRingMesh", ringMb, ringMat, sectorMeshes);

                var beaconMb = new MeshBuilder();
                beaconMb.AddCylinder(new Vector3(0f, towerH * 0.85f, 0f), new Vector3(0f, towerH * 0.85f + 220f, 0f), 4.2f, 1.4f, 8, Color.white, false);
                beaconMb.AddSphere(new Vector3(0f, towerH * 0.92f, 0f), towerR * 0.45f, 10, 14, Color.white);
                SpawnMesh(keepRoot.transform, "FactionBeacon", beaconMb, beaconMat, sectorMeshes);

                spinners.Add(new Spinner
                {
                    Target = ringHolder.transform,
                    Axis = Vector3.up,
                    DegPerSec = (i % 2 == 0 ? 5f : -5f)
                });

                crucibleObjectives.Add(new CrucibleObjectiveVisual
                {
                    Id = spec.Id,
                    RingMat = ringMat,
                    BeaconMat = beaconMat,
                    RingTransform = ringHolder.transform,
                    Owner = "neutral"
                });
            }
        }

        void UpdateCrucibleObjectives(JObject wvwState)
        {
            if (crucibleObjectives.Count == 0) return;

            JToken objToken = wvwState != null ? wvwState["objectives"] : null;
            float pulse = 0.84f + 0.16f * Mathf.Sin(animTime * 2.6f);

            for (int i = 0; i < crucibleObjectives.Count; i++)
            {
                var vis = crucibleObjectives[i];
                string owner = ResolveObjectiveOwner(objToken, vis.Id);
                vis.Owner = owner;

                Color baseCol = owner == "solaris"
                    ? ColSolaris
                    : owner == "obsidian"
                        ? ColObsidian
                        : ColNeutral;

                Color tinted = baseCol * pulse;
                tinted.a = 1f;
                if (vis.RingMat != null) vis.RingMat.color = tinted;
                if (vis.BeaconMat != null) vis.BeaconMat.color = Color.Lerp(baseCol, Color.white, 0.2f) * pulse;
            }
        }

        static string ResolveObjectiveOwner(JToken objectivesToken, string id)
        {
            if (objectivesToken == null || string.IsNullOrEmpty(id)) return "neutral";
            JObject match = null;

            if (objectivesToken is JArray arr)
            {
                for (int i = 0; i < arr.Count; i++)
                {
                    if (arr[i] is JObject jo && string.Equals((string)jo["id"], id, StringComparison.OrdinalIgnoreCase))
                    {
                        match = jo;
                        break;
                    }
                }
            }
            else if (objectivesToken is JObject map)
            {
                match = map[id] as JObject;
            }

            if (match == null) return "neutral";
            string raw = (string)match["owner"] ?? (string)match["faction"] ?? "neutral";
            raw = raw.Trim().ToLowerInvariant();
            if (raw == "solaris" || raw == "obsidian") return raw;
            return "neutral";
        }

        // =====================================================================
        // 8. STRIKE / RAID ARENA — Sovereign Containment Arena at (0, 0, 0)
        // =====================================================================
        void BuildStrikeContainmentArena(Transform parent)
        {
            var anchor = CreateChild(parent, "SovereignContainmentArena", Src(0f, 0f, 0f));

            Material obsidianMat = MakeLitMaterial(0.84f, 0.24f, sectorMaterials);
            Material goldGlowMat = MakeGlowMaterial(ParseHex("#ffd166"), sectorMaterials);
            Material magentaGlowMat = MakeGlowMaterial(ParseHex("#ff2a7a"), sectorMaterials);
            Material auraFieldMat = MakeTranslucentMaterial(WithAlpha(ParseHex("#ff2a7a"), 0.16f), sectorMaterials);

            Color obsidianDark = ParseHex("#14111c");
            Color obsidianPlate = ParseHex("#261f34");
            Color imperialGold = ParseHex("#d4a44a");

            // 1. Massive tiered concentric glowing obsidian + gold/magenta orbital containment rings
            float[] ringRadii = { 185f, 265f, 355f };
            float[] ringTube = { 9.5f, 11.5f, 13.5f };
            float[] ringSpeeds = { 5.4f, -3.6f, 2.2f };
            Vector3[] ringTilts =
            {
                new Vector3(16f, 0f, 10f),
                new Vector3(-18f, 0f, -14f),
                new Vector3(8f, 0f, -20f)
            };

            for (int r = 0; r < ringRadii.Length; r++)
            {
                var ringPivot = CreateChild(anchor.transform, "ContainmentRing_" + r, new Vector3(0f, (r - 1) * 18f, 0f));
                ringPivot.transform.localRotation = Quaternion.Euler(ringTilts[r]);

                var frameMb = new MeshBuilder();
                frameMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, ringRadii[r], ringTube[r], 0f, Mathf.PI * 2f, 52, 8, r % 2 == 0 ? obsidianDark : obsidianPlate);
                frameMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, ringRadii[r] + ringTube[r] + 3.5f, 3.2f, 0f, Mathf.PI * 2f, 52, 6, imperialGold);

                int emitterCount = 8 + r * 4;
                for (int e = 0; e < emitterCount; e++)
                {
                    float a = e * (Mathf.PI * 2f / emitterCount);
                    Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                    frameMb.AddBox(dir * (ringRadii[r] + 15f), new Vector3(10f, 14f, 22f), rot, obsidianPlate);
                }
                SpawnMesh(ringPivot.transform, "ContainmentFrame", frameMb, obsidianMat, sectorMeshes);

                var innerBandMb = new MeshBuilder();
                innerBandMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, ringRadii[r] - ringTube[r] - 3f, 2.8f, 0f, Mathf.PI * 2f, 52, 6, Color.white);
                SpawnMesh(ringPivot.transform, "ContainmentEnergyBand", innerBandMb, r % 2 == 0 ? magentaGlowMat : goldGlowMat, sectorMeshes);

                spinners.Add(new Spinner { Target = ringPivot.transform, Axis = Vector3.up, DegPerSec = ringSpeeds[r] });
            }

            // Equatorial arena floor boundary halo below the boss flight volume
            var floorRingMb = new MeshBuilder();
            floorRingMb.AddTorusArc(new Vector3(0f, -115f, 0f), Vector3.up, Vector3.right, 310f, 5.5f, 0f, Mathf.PI * 2f, 60, 8, obsidianPlate);
            SpawnMesh(anchor.transform, "ArenaFloorFrame", floorRingMb, obsidianMat, sectorMeshes);

            var floorGlowMb = new MeshBuilder();
            floorGlowMb.AddTorusArc(new Vector3(0f, -110f, 0f), Vector3.up, Vector3.right, 304f, 2.6f, 0f, Mathf.PI * 2f, 60, 6, Color.white);
            SpawnMesh(anchor.transform, "ArenaFloorGlow", floorGlowMb, goldGlowMat, sectorMeshes);

            // 2. 4 towering perimeter monolith pylons around the boss arena
            var pylonHullMb = new MeshBuilder();
            var pylonGoldMb = new MeshBuilder();
            var pylonMagentaMb = new MeshBuilder();
            const float PylonRadius = 310f;

            for (int i = 0; i < 4; i++)
            {
                float a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 inward = -radial;
                Vector3 basePos = radial * PylonRadius;
                Quaternion faceCenter = Quaternion.LookRotation(inward, Vector3.up);

                // Towering tapered obsidian monolith shaft (440m tall)
                pylonHullMb.AddCylinder(basePos + new Vector3(0f, -210f, 0f), basePos + new Vector3(0f, -95f, 0f), 32f, 24f, 6, obsidianDark, true);
                pylonHullMb.AddCylinder(basePos + new Vector3(0f, -95f, 0f), basePos + new Vector3(0f, 135f, 0f), 22f, 14f, 6, obsidianPlate, true);
                pylonHullMb.AddCylinder(basePos + new Vector3(0f, 135f, 0f), basePos + new Vector3(0f, 230f, 0f), 13f, 3.5f, 6, obsidianDark, true);

                // Imperial gold structural collars + inward containment prongs
                pylonHullMb.AddTorusArc(basePos + new Vector3(0f, -60f, 0f), Vector3.up, Vector3.right, 27f, 4.2f, 0f, Mathf.PI * 2f, 18, 6, imperialGold);
                pylonHullMb.AddTorusArc(basePos + new Vector3(0f, 45f, 0f), Vector3.up, Vector3.right, 21f, 3.6f, 0f, Mathf.PI * 2f, 18, 6, imperialGold);
                pylonHullMb.AddTorusArc(basePos + new Vector3(0f, 135f, 0f), Vector3.up, Vector3.right, 16f, 3.0f, 0f, Mathf.PI * 2f, 16, 6, imperialGold);
                pylonHullMb.AddBox(basePos + inward * 24f + new Vector3(0f, 45f, 0f), new Vector3(12f, 18f, 36f), faceCenter, obsidianDark);
                pylonHullMb.AddBox(basePos + inward * 28f + new Vector3(0f, -60f, 0f), new Vector3(14f, 20f, 42f), faceCenter, obsidianDark);

                // Glowing crimson-magenta rune channel facing the arena center + containment tether
                pylonMagentaMb.AddBox(basePos + inward * 19f + new Vector3(0f, 15f, 0f), new Vector3(4.2f, 240f, 2.2f), faceCenter, Color.white);
                pylonMagentaMb.AddCylinder(basePos + inward * 34f + new Vector3(0f, 45f, 0f), radial * 190f + new Vector3(0f, 12f, 0f), 2.4f, 1.4f, 6, Color.white, false);

                // Crowning imperial gold orb & vertical sky-piercing beam
                Vector3 crownPos = basePos + new Vector3(0f, 238f, 0f);
                pylonGoldMb.AddSphere(crownPos, 13f, 10, 14, Color.white);
                pylonGoldMb.AddCylinder(crownPos, crownPos + new Vector3(0f, 120f, 0f), 3.2f, 1.0f, 6, Color.white, false);

                // Floating containment crystal sentinel above each pylon
                var crystalNode = CreateChild(anchor.transform, "PylonSentinel_" + i, basePos + inward * 42f + new Vector3(0f, 165f, 0f));
                var cMb = new MeshBuilder();
                cMb.AddCylinder(new Vector3(0f, -14f, 0f), new Vector3(0f, 0f, 0f), 0.5f, 8.5f, 4, Color.white, false);
                cMb.AddCylinder(new Vector3(0f, 0f, 0f), new Vector3(0f, 14f, 0f), 8.5f, 0.5f, 4, Color.white, false);
                SpawnMesh(crystalNode.transform, "SentinelCrystal", cMb, i % 2 == 0 ? goldGlowMat : magentaGlowMat, sectorMeshes);
                spinners.Add(new Spinner { Target = crystalNode.transform, Axis = Vector3.up, DegPerSec = i % 2 == 0 ? 28f : -28f });
                floaters.Add(new Floater
                {
                    Target = crystalNode.transform,
                    BaseLocalPos = crystalNode.transform.localPosition,
                    Amplitude = 14f,
                    Speed = 1.1f + i * 0.18f,
                    Phase = i * 1.57f
                });
            }

            SpawnMesh(anchor.transform, "PerimeterMonolithPylons", pylonHullMb, obsidianMat, sectorMeshes);
            SpawnMesh(anchor.transform, "MonolithGoldCrowns", pylonGoldMb, goldGlowMat, sectorMeshes);
            SpawnMesh(anchor.transform, "MonolithMagentaRunes", pylonMagentaMb, magentaGlowMat, sectorMeshes);

            // 3. Dramatic Boss Aura Rings framing the central raid encounter
            var auraRingA = CreateChild(anchor.transform, "BossAuraRingGold", Vector3.zero);
            auraRingA.transform.localRotation = Quaternion.Euler(28f, 0f, 18f);
            var auraAMb = new MeshBuilder();
            auraAMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 92f, 3.6f, 0f, Mathf.PI * 2f, 48, 8, Color.white);
            auraAMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 102f, 1.5f, 0f, Mathf.PI * 2f, 48, 6, ParseHex("#fff0b3"));
            SpawnMesh(auraRingA.transform, "BossAuraRingAMesh", auraAMb, goldGlowMat, sectorMeshes);
            spinners.Add(new Spinner { Target = auraRingA.transform, Axis = Vector3.up, DegPerSec = 14f });

            var auraRingB = CreateChild(anchor.transform, "BossAuraRingMagenta", Vector3.zero);
            auraRingB.transform.localRotation = Quaternion.Euler(-32f, 0f, -22f);
            var auraBMb = new MeshBuilder();
            auraBMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 118f, 3.2f, 0f, Mathf.PI * 2f, 48, 8, Color.white);
            auraBMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 128f, 1.4f, 0f, Mathf.PI * 2f, 48, 6, ParseHex("#ff80b5"));
            SpawnMesh(auraRingB.transform, "BossAuraRingBMesh", auraBMb, magentaGlowMat, sectorMeshes);
            spinners.Add(new Spinner { Target = auraRingB.transform, Axis = Vector3.up, DegPerSec = -11f });

            // Translucent crimson-magenta vertical containment aura veil around the core
            var veilMb = new MeshBuilder();
            veilMb.AddCylinder(new Vector3(0f, -125f, 0f), new Vector3(0f, 125f, 0f), 145f, 145f, 32, Color.white, false);
            SpawnMesh(anchor.transform, "BossContainmentAuraVeil", veilMb, auraFieldMat, sectorMeshes);

            // Pulsing imperial gold & crimson-magenta energy animations
            pulsers.Add(new Pulser
            {
                Mat = goldGlowMat,
                ColorA = ParseHex("#d49b2a"),
                ColorB = ParseHex("#fff2b2"),
                Speed = 2.1f,
                Phase = 0f
            });
            pulsers.Add(new Pulser
            {
                Mat = magentaGlowMat,
                ColorA = ParseHex("#b8104c"),
                ColorB = ParseHex("#ff4d94"),
                Speed = 2.9f,
                Phase = 1.2f
            });
        }

        // =====================================================================
        // 9. WORLD BOSS AURA & PHASE SHIELD SHELL (Stage 3 Boss live position)
        // =====================================================================
        void EnsureBossAura()
        {
            if (bossAura != null) return;
            EnsureOriginRoot();

            var root = CreateChild(originRoot.transform, "WorldBossAura", Vector3.zero);
            var ba = new BossAuraVisual { Root = root };

            // Tall translucent beacon pillar visible across the entire sector
            ba.PillarOuterMat = MakeTranslucentMaterial(WithAlpha(ColBossGold, 0.24f), bossMaterials);
            ba.PillarCoreMat = MakeGlowMaterial(ColBossGold, bossMaterials);
            var pillarOuterMb = new MeshBuilder();
            pillarOuterMb.AddCylinder(new Vector3(0f, -260f, 0f), new Vector3(0f, 440f, 0f), 11f, 6.5f, 12, Color.white, false);
            SpawnMesh(root.transform, "BossBeaconOuter", pillarOuterMb, ba.PillarOuterMat, bossMeshes);

            var pillarCoreMb = new MeshBuilder();
            pillarCoreMb.AddCylinder(new Vector3(0f, -240f, 0f), new Vector3(0f, 420f, 0f), 3.2f, 1.8f, 8, Color.white, false);
            SpawnMesh(root.transform, "BossBeaconCore", pillarCoreMb, ba.PillarCoreMat, bossMeshes);

            // Ambient boss-presence ring (always visible while Stage 3 boss is alive)
            ba.PresenceMat = MakeGlowMaterial(ColBossGold, bossMaterials);
            var presObj = CreateChild(root.transform, "BossPresenceRing", Vector3.zero);
            var presMb = new MeshBuilder();
            presMb.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 64f, 2.4f, 0f, Mathf.PI * 2f, 40, 8, Color.white);
            SpawnMesh(presObj.transform, "PresenceRingMesh", presMb, ba.PresenceMat, bossMeshes);
            ba.PresenceRing = presObj.transform;

            // Phase Shield Shell (translucent pulsing cyan/gold sphere when shieldActive == true)
            ba.ShieldMat = MakeTranslucentMaterial(WithAlpha(ColBossCyan, 0.28f), bossMaterials);
            var shieldObj = CreateChild(root.transform, "BossPhaseShield", Vector3.zero);
            var shieldMb = new MeshBuilder();
            shieldMb.AddSphere(Vector3.zero, 56f, 14, 22, Color.white);
            SpawnMesh(shieldObj.transform, "ShieldSphereMesh", shieldMb, ba.ShieldMat, bossMeshes);
            ba.ShieldObj = shieldObj;
            ba.ShieldTransform = shieldObj.transform;

            // Enraged pulsing crimson-magenta counter-rotating rings (when enraged == true)
            var enrageObj = CreateChild(root.transform, "BossEnrageRings", Vector3.zero);
            ba.EnrageMatA = MakeGlowMaterial(ColBossCrimson, bossMaterials);
            ba.EnrageMatB = MakeGlowMaterial(ColBossMagenta, bossMaterials);

            var eRingA = CreateChild(enrageObj.transform, "EnrageRingA", Vector3.zero);
            eRingA.transform.localRotation = Quaternion.Euler(34f, 0f, 18f);
            var eMbA = new MeshBuilder();
            eMbA.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 74f, 3.4f, 0f, Mathf.PI * 2f, 44, 8, Color.white);
            SpawnMesh(eRingA.transform, "EnrageRingAMesh", eMbA, ba.EnrageMatA, bossMeshes);

            var eRingB = CreateChild(enrageObj.transform, "EnrageRingB", Vector3.zero);
            eRingB.transform.localRotation = Quaternion.Euler(-38f, 0f, -22f);
            var eMbB = new MeshBuilder();
            eMbB.AddTorusArc(Vector3.zero, Vector3.up, Vector3.right, 88f, 2.8f, 0f, Mathf.PI * 2f, 44, 8, Color.white);
            SpawnMesh(eRingB.transform, "EnrageRingBMesh", eMbB, ba.EnrageMatB, bossMeshes);

            ba.EnrageObj = enrageObj;
            ba.EnrageRingA = eRingA.transform;
            ba.EnrageRingB = eRingB.transform;

            root.SetActive(false);
            bossAura = ba;
        }

        void UpdateBossAura(JObject metaEventState, float dt)
        {
            if (!TryReadActiveBoss(metaEventState, out Vector3 srcPos, out bool shieldActive, out bool enraged))
            {
                if (bossAura != null && bossAura.Root != null && bossAura.Root.activeSelf)
                    bossAura.Root.SetActive(false);
                return;
            }

            EnsureBossAura();
            if (bossAura == null || bossAura.Root == null) return;

            if (!bossAura.Root.activeSelf)
                bossAura.Root.SetActive(true);

            bossAura.Root.transform.localPosition = Src(srcPos.x, srcPos.y, srcPos.z);

            float pulse = 0.5f + 0.5f * Mathf.Sin(animTime * 4.2f);
            float fastPulse = 0.5f + 0.5f * Mathf.Sin(animTime * 7.5f);

            // Beacon pillar color adapts to state (enraged crimson, shielded cyan-gold, default gold)
            Color pillarBase = enraged
                ? Color.Lerp(ColBossCrimson, ColBossMagenta, fastPulse)
                : shieldActive
                    ? Color.Lerp(ColBossCyan, ColBossGold, pulse)
                    : ColBossGold;
            if (bossAura.PillarOuterMat != null)
                bossAura.PillarOuterMat.color = WithAlpha(pillarBase, 0.18f + 0.12f * pulse);
            if (bossAura.PillarCoreMat != null)
                bossAura.PillarCoreMat.color = Color.Lerp(pillarBase, Color.white, 0.25f);

            if (bossAura.PresenceRing != null)
                bossAura.PresenceRing.Rotate(Vector3.up, 22f * dt, Space.Self);
            if (bossAura.PresenceMat != null)
                bossAura.PresenceMat.color = pillarBase * (0.85f + 0.15f * pulse);

            // Phase Shield Shell
            if (bossAura.ShieldObj != null)
            {
                if (bossAura.ShieldObj.activeSelf != shieldActive)
                    bossAura.ShieldObj.SetActive(shieldActive);
                if (shieldActive)
                {
                    float s = 1f + 0.045f * Mathf.Sin(animTime * 3.6f);
                    bossAura.ShieldTransform.localScale = new Vector3(s, s, s);
                    bossAura.ShieldTransform.Rotate(Vector3.up, 14f * dt, Space.Self);
                    if (bossAura.ShieldMat != null)
                    {
                        Color shieldCol = Color.Lerp(ColBossCyan, ColBossGold, pulse * 0.55f);
                        bossAura.ShieldMat.color = WithAlpha(shieldCol, 0.22f + 0.14f * pulse);
                    }
                }
            }

            // Enraged Rings
            if (bossAura.EnrageObj != null)
            {
                if (bossAura.EnrageObj.activeSelf != enraged)
                    bossAura.EnrageObj.SetActive(enraged);
                if (enraged)
                {
                    bossAura.EnrageRingA.Rotate(Vector3.up, 52f * dt, Space.Self);
                    bossAura.EnrageRingB.Rotate(Vector3.up, -44f * dt, Space.Self);
                    if (bossAura.EnrageMatA != null)
                        bossAura.EnrageMatA.color = Color.Lerp(ColBossCrimson, ColBossMagenta, fastPulse);
                    if (bossAura.EnrageMatB != null)
                        bossAura.EnrageMatB.color = Color.Lerp(ColBossMagenta, ColBossCrimson, fastPulse);
                }
            }
        }

        static bool TryReadActiveBoss(JObject metaEventState, out Vector3 srcPos, out bool shieldActive, out bool enraged)
        {
            srcPos = Vector3.zero;
            shieldActive = false;
            enraged = false;
            if (metaEventState == null) return false;

            JObject boss = metaEventState["boss"] as JObject;
            if (boss == null) return false;

            double hp = ReadDouble(boss, "hp", 0.0);
            if (hp <= 0.0) return false;

            JToken posToken = boss["pos"];
            if (posToken is JObject posObj)
            {
                if (posObj["x"] == null || posObj["y"] == null || posObj["z"] == null) return false;
                srcPos = new Vector3(
                    (float)ReadDouble(posObj, "x", 0.0),
                    (float)ReadDouble(posObj, "y", 0.0),
                    (float)ReadDouble(posObj, "z", 0.0));
            }
            else if (posToken is JArray posArr && posArr.Count >= 3)
            {
                srcPos = new Vector3(
                    (float)(posArr[0]?.Value<double>() ?? 0.0),
                    (float)(posArr[1]?.Value<double>() ?? 0.0),
                    (float)(posArr[2]?.Value<double>() ?? 0.0));
            }
            else
            {
                return false;
            }

            shieldActive = boss["shieldActive"]?.Type == JTokenType.Boolean && (bool)boss["shieldActive"];
            enraged = boss["enraged"]?.Type == JTokenType.Boolean && (bool)boss["enraged"];
            return true;
        }

        static double ReadDouble(JObject obj, string key, double fallback)
        {
            if (obj == null) return fallback;
            JToken t = obj[key];
            if (t == null) return fallback;
            if (t.Type == JTokenType.Float || t.Type == JTokenType.Integer)
                return t.Value<double>();
            return fallback;
        }

        // =====================================================================
        // ANIMATION LOOP
        // =====================================================================
        void UpdateAnimations(float dt)
        {
            for (int i = 0; i < spinners.Count; i++)
            {
                var sp = spinners[i];
                if (sp.Target != null)
                    sp.Target.Rotate(sp.Axis, sp.DegPerSec * dt, Space.Self);
            }

            for (int i = 0; i < pulsers.Count; i++)
            {
                var p = pulsers[i];
                if (p.Mat == null) continue;
                float s = Mathf.Sin(animTime * p.Speed + p.Phase);
                float t = p.Blink ? (s > 0.15f ? 1f : 0f) : (0.5f + 0.5f * s);
                p.Mat.color = Color.Lerp(p.ColorA, p.ColorB, t);
            }

            for (int i = 0; i < floaters.Count; i++)
            {
                var f = floaters[i];
                if (f.Target == null) continue;
                if (f.WrapUpward)
                {
                    float frac = Mathf.Repeat(animTime * f.Speed + f.Phase, 1f);
                    f.Target.localPosition = f.BaseLocalPos + new Vector3(0f, (frac - 0.5f) * f.Amplitude, 0f);
                }
                else
                {
                    float y = Mathf.Sin(animTime * f.Speed + f.Phase) * f.Amplitude;
                    f.Target.localPosition = f.BaseLocalPos + new Vector3(0f, y, 0f);
                }
            }
        }

        // =====================================================================
        // HELPERS & SHADER / MATERIAL FACTORY
        // =====================================================================
        static Vector3 Src(float x, float y, float z) => new Vector3(x, y, -z);

        static Color ParseHex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c)) return c;
            return Color.white;
        }

        static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        static GameObject CreateChild(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go;
        }

        static Material MakeLitMaterial(float metalness, float roughness, List<Material> owner)
        {
            Shader s = Shader.Find("QUB3/OriginalVertexLit")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Standard");
            var m = new Material(s) { color = Color.white };
            if (m.HasProperty("_Standard")) m.SetFloat("_Standard", 1f);
            if (m.HasProperty("_Metalness")) m.SetFloat("_Metalness", metalness);
            if (m.HasProperty("_Roughness")) m.SetFloat("_Roughness", roughness);
            owner.Add(m);
            return m;
        }

        static Material MakeGlowMaterial(Color tint, List<Material> owner)
        {
            Shader s = Shader.Find("QUB3/OriginalVertexGlow")
                ?? Shader.Find("Unlit/Color")
                ?? Shader.Find("Sprites/Default");
            var m = new Material(s) { color = tint };
            owner.Add(m);
            return m;
        }

        static Material MakeTranslucentMaterial(Color tint, List<Material> owner)
        {
            Shader s = Shader.Find("QUB3/CreatureTransparent")
                ?? Shader.Find("Sprites/Default")
                ?? Shader.Find("Unlit/Color");
            var m = new Material(s) { color = tint };
            if (m.HasProperty("_Unlit")) m.SetFloat("_Unlit", 1f);
            if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
            owner.Add(m);
            return m;
        }

        static GameObject SpawnMesh(Transform parent, string name, MeshBuilder builder, Material material, List<Mesh> meshOwner)
        {
            if (builder.VertexCount == 0) return null;
            Mesh mesh = builder.ToMesh(name);
            meshOwner.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        // =====================================================================
        // COMPACT PROCEDURAL MESH BUILDER (vertex-colored, crisp normals)
        // =====================================================================
        sealed class MeshBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>(256);
            readonly List<Vector3> norms = new List<Vector3>(256);
            readonly List<Color> cols = new List<Color>(256);
            readonly List<int> tris = new List<int>(512);

            public int VertexCount => verts.Count;

            void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color col)
            {
                int i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                cols.Add(col); cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
                tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
            }

            public void AddBox(Vector3 center, Vector3 size, Quaternion rot, Color col)
            {
                Vector3 h = size * 0.5f;
                Vector3[] p =
                {
                    center + rot * new Vector3(-h.x, -h.y, -h.z),
                    center + rot * new Vector3( h.x, -h.y, -h.z),
                    center + rot * new Vector3( h.x,  h.y, -h.z),
                    center + rot * new Vector3(-h.x,  h.y, -h.z),
                    center + rot * new Vector3(-h.x, -h.y,  h.z),
                    center + rot * new Vector3( h.x, -h.y,  h.z),
                    center + rot * new Vector3( h.x,  h.y,  h.z),
                    center + rot * new Vector3(-h.x,  h.y,  h.z),
                };
                AddQuad(p[0], p[3], p[2], p[1], rot * Vector3.back, col);
                AddQuad(p[5], p[6], p[7], p[4], rot * Vector3.forward, col);
                AddQuad(p[4], p[7], p[3], p[0], rot * Vector3.left, col);
                AddQuad(p[1], p[2], p[6], p[5], rot * Vector3.right, col);
                AddQuad(p[3], p[7], p[6], p[2], rot * Vector3.up, col);
                AddQuad(p[4], p[0], p[1], p[5], rot * Vector3.down, col);
            }

            public void AddCylinder(Vector3 p0, Vector3 p1, float r0, float r1, int sides, Color col, bool capEnds)
            {
                Vector3 axis = p1 - p0;
                float len = axis.magnitude;
                if (len < 1e-4f || sides < 3) return;
                Vector3 up = axis / len;
                Vector3 refVec = Mathf.Abs(Vector3.Dot(up, Vector3.up)) < 0.95f ? Vector3.up : Vector3.right;
                Vector3 right = Vector3.Cross(up, refVec).normalized;
                Vector3 fwd = Vector3.Cross(right, up).normalized;

                int baseIdx = verts.Count;
                for (int i = 0; i <= sides; i++)
                {
                    float a = (float)i / sides * Mathf.PI * 2f;
                    Vector3 radial = right * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                    verts.Add(p0 + radial * r0);
                    norms.Add(radial);
                    cols.Add(col);
                    verts.Add(p1 + radial * r1);
                    norms.Add(radial);
                    cols.Add(col);
                }
                for (int i = 0; i < sides; i++)
                {
                    int k = baseIdx + i * 2;
                    tris.Add(k); tris.Add(k + 1); tris.Add(k + 3);
                    tris.Add(k); tris.Add(k + 3); tris.Add(k + 2);
                }

                if (capEnds)
                {
                    if (r0 > 1e-3f) AddDiskCap(p0, -up, right, fwd, r0, sides, col, true);
                    if (r1 > 1e-3f) AddDiskCap(p1, up, right, fwd, r1, sides, col, false);
                }
            }

            void AddDiskCap(Vector3 center, Vector3 normal, Vector3 right, Vector3 fwd, float r, int sides, Color col, bool flip)
            {
                int cIdx = verts.Count;
                verts.Add(center); norms.Add(normal); cols.Add(col);
                for (int i = 0; i <= sides; i++)
                {
                    float a = (float)i / sides * Mathf.PI * 2f;
                    Vector3 radial = right * Mathf.Cos(a) + fwd * Mathf.Sin(a);
                    verts.Add(center + radial * r);
                    norms.Add(normal);
                    cols.Add(col);
                }
                for (int i = 0; i < sides; i++)
                {
                    if (flip) { tris.Add(cIdx); tris.Add(cIdx + 1 + i); tris.Add(cIdx + 2 + i); }
                    else { tris.Add(cIdx); tris.Add(cIdx + 2 + i); tris.Add(cIdx + 1 + i); }
                }
            }

            public void AddTorusArc(
                Vector3 center, Vector3 axis, Vector3 refRight,
                float majorR, float tubeR,
                float startRad, float endRad,
                int arcSegs, int tubeSegs, Color col)
            {
                Vector3 up = axis.normalized;
                Vector3 right = (refRight - up * Vector3.Dot(refRight, up)).normalized;
                if (right.sqrMagnitude < 1e-4f) right = Vector3.Cross(up, Vector3.up).normalized;
                Vector3 fwd = Vector3.Cross(up, right).normalized;

                int baseIdx = verts.Count;
                int ringStride = tubeSegs + 1;
                for (int i = 0; i <= arcSegs; i++)
                {
                    float u = Mathf.Lerp(startRad, endRad, (float)i / arcSegs);
                    Vector3 radial = right * Mathf.Cos(u) + fwd * Mathf.Sin(u);
                    Vector3 ringCenter = center + radial * majorR;
                    for (int j = 0; j <= tubeSegs; j++)
                    {
                        float v = (float)j / tubeSegs * Mathf.PI * 2f;
                        Vector3 n = radial * Mathf.Cos(v) + up * Mathf.Sin(v);
                        verts.Add(ringCenter + n * tubeR);
                        norms.Add(n);
                        cols.Add(col);
                    }
                }

                for (int i = 0; i < arcSegs; i++)
                {
                    int r0 = baseIdx + i * ringStride;
                    int r1 = r0 + ringStride;
                    for (int j = 0; j < tubeSegs; j++)
                    {
                        tris.Add(r0 + j); tris.Add(r1 + j); tris.Add(r1 + j + 1);
                        tris.Add(r0 + j); tris.Add(r1 + j + 1); tris.Add(r0 + j + 1);
                    }
                }
            }

            public void AddSphere(Vector3 center, float radius, int latSegs, int lonSegs, Color col)
            {
                int baseIdx = verts.Count;
                int stride = lonSegs + 1;
                for (int lat = 0; lat <= latSegs; lat++)
                {
                    float theta = (float)lat / latSegs * Mathf.PI;
                    float sinT = Mathf.Sin(theta);
                    float cosT = Mathf.Cos(theta);
                    for (int lon = 0; lon <= lonSegs; lon++)
                    {
                        float phi = (float)lon / lonSegs * Mathf.PI * 2f;
                        Vector3 n = new Vector3(sinT * Mathf.Cos(phi), cosT, sinT * Mathf.Sin(phi));
                        verts.Add(center + n * radius);
                        norms.Add(n);
                        cols.Add(col);
                    }
                }
                for (int lat = 0; lat < latSegs; lat++)
                {
                    int r0 = baseIdx + lat * stride;
                    int r1 = r0 + stride;
                    for (int lon = 0; lon < lonSegs; lon++)
                    {
                        tris.Add(r0 + lon); tris.Add(r0 + lon + 1); tris.Add(r1 + lon + 1);
                        tris.Add(r0 + lon); tris.Add(r1 + lon + 1); tris.Add(r1 + lon);
                    }
                }
            }

            public void AddRibArch(
                Vector3 baseCenter, Vector3 outDir, Vector3 upDir, Vector3 tangentDir,
                float span, float height, float thickness, int segs, Color col)
            {
                Vector3 prev = baseCenter;
                for (int i = 1; i <= segs; i++)
                {
                    float t = (float)i / segs;
                    float ang = t * Mathf.PI * 0.88f;
                    float outDist = Mathf.Sin(ang) * span;
                    float upDist = (1f - Mathf.Cos(ang)) * height * 0.65f;
                    Vector3 next = baseCenter + outDir * outDist + upDir * upDist;
                    float r0 = Mathf.Lerp(thickness, thickness * 0.35f, (float)(i - 1) / segs);
                    float r1 = Mathf.Lerp(thickness, thickness * 0.35f, t);
                    AddCylinder(prev, next, r0, r1, 6, col, i == segs);
                    prev = next;
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > 65000)
                    mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
