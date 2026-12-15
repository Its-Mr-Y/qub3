using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Draw-only, bounded exhaust and historical trails. Slots are reused across actor IDs, but
    // never across identity/spawn/geometry without clearing all 28 previous world positions.
    // Root is unparented: trail vertices and sampled positions are floating-origin local.
    public sealed class ShipFxView : IDisposable
    {
        const int Capacity = 64;
        readonly Slot[] slots = new Slot[Capacity];
        readonly Dictionary<int, Slot> active = new Dictionary<int, Slot>();
        readonly GameObject root;
        readonly Mesh quad;
        readonly Material glow, lines;
        readonly ShipAchievementPlume plume;
        ShipEnhancedEngineFlame flame;
        // Set by WorldView from the enhanced-combat (EnhancedGraphics) setting each frame.
        public bool EnhancedCombat;
        bool disposed;

        sealed class Slot
        {
            public int Index, Spawn;
            public RemoteShip Actor;
            public string GeometryKey;
            public GameObject Sprite, Trail;
            public Mesh TrailMesh;
            public MeshRenderer SpriteRenderer, TrailRenderer;
            public readonly Vector3[] Points = new Vector3[ShipFxRules.TrailPoints];
            public readonly Color[] Colors = new Color[ShipFxRules.TrailPoints];
            public readonly Color[] Pulsed = new Color[ShipFxRules.TrailPoints];
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public double Clock, ExhaustTime;
            public bool Primed, Boosting, QualitySet;
            public NativeVisualQuality Quality;
            public float Socket, HullSize, BoundsSizeX, BoundsSizeZ;
            public string TrailId;
            public Color Core, Edge, Idle, BoostColor;
        }

        public ShipFxView()
        {
            var shader = Resources.Load<Shader>("ShipFxAdditive");
            if (!shader) throw new InvalidOperationException("Missing original ship FX additive shader");
            root = new GameObject("Scoped original ship FX pool");
            try
            {
                glow = new Material(shader) { name = "Original engine glow" };
                glow.SetFloat("_Radial", 1);
                lines = new Material(shader) { name = "Original trail lines" };
                quad = new Mesh { name = "Shared source glow sprite" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                    new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                plume = new ShipAchievementPlume();
                flame = new ShipEnhancedEngineFlame(root.transform, Capacity);
                if (!flame.Available) { flame.Dispose(); flame = null; } // Missing shader: silently off.
            }
            catch { Dispose(); throw; }
        }

        static bool TryBodyBounds(SectorActorVisual model, float hullSize, out float sizeX, out float sizeZ)
        {
            sizeX = sizeZ = hullSize;
            if (!model || !model.Model) return false;
            foreach (Transform child in model.Model.transform)
            {
                if (child.name.EndsWith(" body", StringComparison.Ordinal) || child.name == "Original material 0")
                {
                    var filter = child.GetComponent<MeshFilter>();
                    var mesh = filter ? filter.sharedMesh : null;
                    if (!mesh || mesh.vertexCount == 0) return false;
                    var size = mesh.bounds.size;
                    if (size.x <= 0 || size.z <= 0) return false;
                    float scaleRatio = hullSize > 0 && model.Model.transform.localScale.x > 0
                        ? model.Model.transform.localScale.x / hullSize
                        : 1f;
                    sizeX = size.x * scaleRatio;
                    sizeZ = size.z * scaleRatio;
                    return true;
                }
            }
            return false;
        }

        Slot Acquire(int id, RemoteShip actor, int spawn, string geometry, int stage, Color teamColor, SectorActorVisual model)
        {
            if (!active.TryGetValue(id, out var slot))
            {
                for (int i = 0; i < Capacity; i++)
                    if (slots[i] == null || slots[i].Actor == null)
                    {
                        slot = slots[i] ?? (slots[i] = MakeSlot(i));
                        break;
                    }
                if (slot == null) return null; // Bound effect pool; do not evict another actor.
                active.Add(id, slot);
            }
            if (!ReferenceEquals(slot.Actor, actor) || slot.Spawn != spawn || slot.GeometryKey != geometry)
            {
                slot.Actor = actor;
                slot.Spawn = spawn;
                slot.GeometryKey = geometry;
                slot.Primed = false;
                slot.QualitySet = false;
                slot.Socket = ShipFxRules.EngineSocket(OriginalArt.Catalog, actor.Loadout, stage);
                var lo = actor.Loadout;
                string hull = (string)lo["hull"];
                slot.HullSize = (float)OriginalArt.Catalog["hulls"][hull]["size"];
                TryBodyBounds(model, slot.HullSize, out slot.BoundsSizeX, out slot.BoundsSizeZ);
                slot.TrailId = (string)lo["trail"];
                string[] recipe = null;
                if (!string.IsNullOrEmpty(slot.TrailId)) trailColors.TryGetValue(slot.TrailId, out recipe);
                int engine = (int?)lo["eng"] ?? 0;
                if (engine < 0 || engine >= ((JArray)OriginalArt.Catalog["engines"]).Count)
                { Hide(id); return null; } // No invented engine paint for an unknown loadout.
                var baseColor = OriginalArt.ColorOf((string)OriginalArt.Catalog["engines"][engine][1]);
                slot.Core = recipe == null ? teamColor : OriginalArt.ColorOf(recipe[0]);
                slot.Edge = recipe == null ? slot.Core : OriginalArt.ColorOf(recipe[1]);
                slot.Idle = recipe != null ? slot.Edge :
                    Color.Lerp(baseColor, OriginalArt.ColorOf("#ff8040"), engine != 0 ? .25f : .45f);
                slot.BoostColor = recipe != null ? slot.Core : Color.Lerp(baseColor, Color.white, .35f);
                slot.ExhaustTime = new System.Random(unchecked(id * 131 + spawn)).NextDouble();
                slot.Boosting = false;
                slot.Clock = 0;
                Array.Clear(slot.Points, 0, slot.Points.Length);
                slot.TrailMesh.vertices = slot.Points;
                slot.TrailMesh.RecalculateBounds();
                slot.Sprite.SetActive(false);
                slot.Trail.SetActive(false);
                flame?.Hide(slot.Index);
            }
            return slot;
        }

        Slot MakeSlot(int index)
        {
            var slot = new Slot { Index = index };
            try
            {
                slot.Sprite = new GameObject("Source engine " + index, typeof(MeshFilter), typeof(MeshRenderer));
                slot.Sprite.transform.SetParent(root.transform, false);
                slot.Sprite.GetComponent<MeshFilter>().sharedMesh = quad;
                slot.SpriteRenderer = slot.Sprite.GetComponent<MeshRenderer>();
                slot.SpriteRenderer.sharedMaterial = glow;
                slot.Trail = new GameObject("Source trail " + index, typeof(MeshFilter), typeof(MeshRenderer));
                slot.Trail.transform.SetParent(root.transform, false);
                slot.TrailMesh = new Mesh { name = "Dynamic original 28-point trail" };
                slot.TrailMesh.MarkDynamic();
                var indices = new int[ShipFxRules.TrailPoints];
                for (int i = 0; i < indices.Length; i++) indices[i] = i;
                slot.TrailMesh.vertices = slot.Points;
                slot.TrailMesh.SetIndices(indices, MeshTopology.LineStrip, 0);
                slot.Trail.GetComponent<MeshFilter>().sharedMesh = slot.TrailMesh;
                slot.TrailRenderer = slot.Trail.GetComponent<MeshRenderer>();
                slot.TrailRenderer.sharedMaterial = lines;
                slot.Sprite.SetActive(false);
                slot.Trail.SetActive(false);
                return slot;
            }
            catch
            {
                // Never leave detached FX resources behind if a slot fails midway.
                if (slot.Sprite) { slot.Sprite.SetActive(false); OwnedUnityResources.Release(slot.Sprite); }
                if (slot.Trail) { slot.Trail.SetActive(false); OwnedUnityResources.Release(slot.Trail); }
                OwnedUnityResources.Release(slot.TrailMesh);
                throw;
            }
        }

        // Source S.TRAILS. Shapes use ShipAchievementPlume; stitch/aurora ribbons
        // are not yet represented by their particle geometry (see handoff).
        static readonly Dictionary<string, string[]> trailColors = new Dictionary<string, string[]>
        {
            { "ionBlue", new[] { "#74dfff", "#2878ff" } },
            { "signalRed", new[] { "#ff927e", "#f02d48" } },
            { "arcGreen", new[] { "#acff9b", "#20bf6a" } },
            { "sodiumAmber", new[] { "#ffdf86", "#fc851e" } },
            { "irisViolet", new[] { "#ebc6ff", "#9349ee" } },
            { "xenonWhite", new[] { "#ffffff", "#a9c6d8" } },
            { "slagShower", new[] { "#ffe09b", "#ff6c32" } },
            { "lanternShoal", new[] { "#adffcf", "#20c9bf" } },
            { "bitstream", new[] { "#c6ff8a", "#45c991" } },
            { "slipRings", new[] { "#bceeff", "#598aff" } },
            { "victoryStitch", new[] { "#ffe69c", "#f05274" } },
            { "rimAurora", new[] { "#8affdf", "#ac6afe" } },
        };

        // Browser buildCapital: one additive glow sprite at local (0,0,170), colour #70ffe7 (guardian)
        // or #ff493b (dreadnought), scaled r*(0.5+thr*0.5+boost*0.9)*flicker with r=190.
        // Capitals have no hull trail/plume. Unknown throttle falls back to 0.5 (cosmetic shortcut).
        readonly Dictionary<int, GameObject> capitalGlows = new Dictionary<int, GameObject>();
        readonly Dictionary<int, double> capitalClock = new Dictionary<int, double>();
        readonly MaterialPropertyBlock capitalBlock = new MaterialPropertyBlock();

        void DrawCapital(int id, SectorActorVisual model, Vector3 position, Quaternion rotation, Camera camera,
            double? throttle, bool boost, bool engineOff, bool cloaked, double dt, NativeVisualQuality quality)
        {
            if (!ShipFxRules.EmissionVisible(engineOff, cloaked)) { HideCapital(id); return; }
            if (!capitalGlows.TryGetValue(id, out var go) || !go)
            {
                go = new GameObject("Capital engine glow " + id, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root.transform, false);
                go.GetComponent<MeshFilter>().sharedMesh = quad;
                go.GetComponent<MeshRenderer>().sharedMaterial = glow;
                capitalGlows[id] = go;
                capitalClock[id] = new System.Random(id * 977).NextDouble();
            }
            double t = capitalClock[id] + dt * ShipFxRules.ExhaustRate(boost);
            capitalClock[id] = t;
            go.SetActive(true);
            capitalBlock.SetColor("_Tint", OriginalArt.ColorOf(NpcCapitalGlowRules.ColorHex(model.NpcKind)));
            go.GetComponent<MeshRenderer>().SetPropertyBlock(capitalBlock);
            // Browser +Z stern (170) maps to Unity -Z after OriginalArt Z-reflection.
            go.transform.position = position + rotation * new Vector3(0, 0, -(float)NpcCapitalGlowRules.SocketZ);
            if (camera) go.transform.rotation = camera.transform.rotation;
            go.transform.localScale = Vector3.one * ((float)NpcCapitalGlowRules.Scale(throttle, boost,
                ShipFxRules.EngineFlicker(t)) * (float)ShipFxRules.EngineQualityScale(quality));
        }

        void HideCapital(int id)
        {
            if (!capitalGlows.TryGetValue(id, out var go)) return;
            if (go) { go.SetActive(false); OwnedUnityResources.Release(go); }
            capitalGlows.Remove(id);
            capitalClock.Remove(id);
        }

        public void Hide(int id) { HideSlot(id); HideCapital(id); }

        void HideSlot(int id)
        {
            if (!active.TryGetValue(id, out var s)) return;
            active.Remove(id);
            s.Actor = null;
            s.Primed = false;
            Array.Clear(s.Points, 0, s.Points.Length);
            s.TrailMesh.vertices = s.Points;
            s.TrailMesh.RecalculateBounds();
            flame?.Hide(s.Index);
            s.Sprite.SetActive(false);
            s.Trail.SetActive(false);
        }

        // All old historical trail vertices were in the previous origin's coordinate system.
        // Do not join one origin to another, or render a stale streak on the rebase frame.
        // Boost state is the one last drawn, so a change reaches the clock on the next frame.
        public void BeginFrame(double dt)
        {
            foreach (var s in active.Values) s.ExhaustTime += dt * ShipFxRules.ExhaustRate(s.Boosting);
        }

        public void Rebase()
        {
            foreach (var s in active.Values)
            {
                s.Primed = false;
                Array.Clear(s.Points, 0, s.Points.Length);
                s.TrailMesh.vertices = s.Points;
                s.TrailMesh.RecalculateBounds();
                s.Trail.SetActive(false);
            }
        }

        public void Draw(int id, RemoteShip actor, int spawn, SectorActorVisual model,
            Transform ship, Vector3 position, Quaternion rotation, Camera camera, int stage,
            float radius, double? throttle, bool boost, bool engineOff, bool cloaked, double dt, NativeVisualQuality quality,
            bool hideBody = false)
        {
            if (disposed || !ship || !model || (!hideBody && !ship.gameObject.activeSelf)) { Hide(id); return; }
            if (model.Capital)
            {
                HideSlot(id);
                if (hideBody) { HideCapital(id); return; }
                DrawCapital(id, model, position, rotation, camera, throttle, boost, engineOff, cloaked, dt, quality);
                return;
            }
            HideCapital(id);
            var slot = Acquire(id, actor, spawn, model.GeometryKey, stage, model.LabelColor, model);
            if (slot == null) return;
            // An in-place quality change must not reconnect world-space wake samples
            // from before low mode (or a prior quality tier) to the current ship pose.
            if (ShipFxRules.QualityChanged(ref slot.Quality, ref slot.QualitySet, quality))
            {
                slot.Primed = false;
                slot.Trail.SetActive(false);
            }
            bool emission = ShipFxRules.EmissionVisible(engineOff, cloaked);
            Vector3 tail = position + rotation * new Vector3(0, 0, -radius);
            if (hideBody)
            {
                if (slot.Primed || slot.Trail.activeSelf)
                {
                    Array.Clear(slot.Points, 0, slot.Points.Length);
                    slot.TrailMesh.vertices = slot.Points;
                    slot.TrailMesh.RecalculateBounds();
                }
                slot.Primed = false;
                slot.Clock = 0;
                slot.Trail.SetActive(false);
            }
            else
            {
                // Clear trail history on large warp/respawn/snap/rebase jumps (> 25 m).
                if (slot.Primed && (tail - slot.Points[0]).sqrMagnitude > 625f)
                    slot.Primed = false;
                if (!slot.Primed)
                {
                    for (int i = 0; i < slot.Points.Length; i++) slot.Points[i] = tail;
                    for (int i = 0; i < slot.Colors.Length; i++)
                        slot.Colors[i] = Color.Lerp(slot.Core, slot.Edge, (float)ShipFxRules.TrailBlend(i)) * (float)ShipFxRules.TrailFade(i);
                    slot.Primed = true;
                    slot.Clock = 0;
                }
                if (ShipFxRules.AdvanceTrail(ref slot.Clock, dt))
                    Array.Copy(slot.Points, 0, slot.Points, 1, slot.Points.Length - 1);
                slot.Points[0] = tail;
                slot.TrailMesh.vertices = slot.Points;
                for (int i = 0; i < slot.Colors.Length; i++)
                    slot.Pulsed[i] = slot.Colors[i] * (float)ShipFxRules.TrailPulse(i, slot.ExhaustTime);
                slot.TrailMesh.colors = slot.Pulsed;
                slot.TrailMesh.RecalculateBounds();
                if (ShipFxRules.TrailVisible(quality)) slot.Trail.SetActive(emission && !hideBody);
                else slot.Trail.SetActive(false);
            }
            slot.Boosting = boost;
            // No typed remote throttle on the 1.2–1.5 wire Core view: no guessed 0/0.8.
            bool spriteOn = !hideBody && emission && throttle.HasValue;
            // Browser visualCombatSync gates: enhanced combat, alive/visible (caller only draws
            // those), uncloaked, within 1200 m of the camera, engine on, throttle known.
            flame?.Draw(slot.Index, ShipEnhancedEngineFlameRules.Visible(EnhancedCombat, true, !hideBody, cloaked,
                camera ? (camera.transform.position - position).sqrMagnitude : ShipEnhancedEngineFlameRules.MaxDistanceSquared, engineOff, throttle),
                position, rotation, slot.BoundsSizeX, slot.BoundsSizeZ, slot.HullSize, throttle ?? 0, boost,
                slot.Idle, slot.BoostColor, slot.Socket, slot.ExhaustTime);
            slot.Sprite.SetActive(spriteOn);
            if (!spriteOn) return;
            float scale = (float)ShipFxRules.EngineWorldScale(radius, throttle.Value, boost, ShipFxRules.EngineFlicker(slot.ExhaustTime), slot.HullSize) *
                (float)ShipFxRules.EngineQualityScale(quality);
            slot.Block.SetColor("_Tint", boost ? slot.BoostColor : slot.Idle);
            slot.SpriteRenderer.SetPropertyBlock(slot.Block);
            slot.Sprite.transform.position = position + rotation * new Vector3(0, .2f * slot.HullSize, -slot.Socket);
            if (camera) slot.Sprite.transform.rotation = camera.transform.rotation;
            slot.Sprite.transform.localScale = Vector3.one * scale;
            plume?.Draw(slot.Index, slot.TrailId, slot.Core, slot.Edge,
                slot.Sprite.transform.position, rotation, slot.HullSize, throttle.Value, boost, slot.ExhaustTime);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null) OwnedUnityResources.Release(slots[i].TrailMesh);
            OwnedUnityResources.Release(quad);
            OwnedUnityResources.Release(glow);
            OwnedUnityResources.Release(lines);
            plume?.Dispose();
            flame?.Dispose();
            if (root) { root.SetActive(false); OwnedUnityResources.Release(root); }
            active.Clear();
            capitalGlows.Clear();
            capitalClock.Clear();
        }
    }
}
