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
        double plumeTime;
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
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public System.Random Flicker;
            public double Clock;
            public bool Primed;
            public float Socket, HullSize;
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
            }
            catch { Dispose(); throw; }
        }

        Slot Acquire(int id, RemoteShip actor, int spawn, string geometry, int stage, Color teamColor)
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
                slot.Socket = ShipFxRules.EngineSocket(OriginalArt.Catalog, actor.Loadout, stage);
                var lo = actor.Loadout;
                string hull = (string)lo["hull"];
                slot.HullSize = (float)OriginalArt.Catalog["hulls"][hull]["size"];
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
                slot.Flicker = new System.Random(unchecked(id * 131 + spawn));
                slot.Clock = 0;
                slot.Sprite.SetActive(false);
                slot.Trail.SetActive(false);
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

        public void Hide(int id)
        {
            if (!active.TryGetValue(id, out var s)) return;
            active.Remove(id);
            s.Actor = null;
            s.Primed = false;
            s.Sprite.SetActive(false);
            s.Trail.SetActive(false);
        }

        // All old historical trail vertices were in the previous origin's coordinate system.
        // Do not join one origin to another, or render a stale streak on the rebase frame.
        public void BeginFrame(double dt) => plumeTime += dt;

        public void Rebase()
        {
            foreach (var s in active.Values)
            {
                s.Primed = false;
                s.Trail.SetActive(false);
            }
        }

        public void Draw(int id, RemoteShip actor, int spawn, SectorActorVisual model,
            Transform ship, Vector3 position, Quaternion rotation, Camera camera, int stage,
            float radius, double? throttle, bool boost, bool engineOff, bool cloaked, double dt)
        {
            if (disposed || model.Capital || !ship.gameObject.activeSelf) { Hide(id); return; }
            var slot = Acquire(id, actor, spawn, model.GeometryKey, stage, model.LabelColor);
            if (slot == null) return;
            if (!slot.Primed)
            {
                for (int i = 0; i < slot.Points.Length; i++) slot.Points[i] = position + rotation * new Vector3(0, 0, -radius);
                for (int i = 0; i < slot.Colors.Length; i++)
                    slot.Colors[i] = Color.Lerp(slot.Core, slot.Edge, (float)ShipFxRules.TrailBlend(i)) * (float)ShipFxRules.TrailFade(i);
                slot.TrailMesh.colors = slot.Colors;
                slot.Primed = true;
                slot.Clock = 0;
            }
            if (ShipFxRules.AdvanceTrail(ref slot.Clock, dt))
                Array.Copy(slot.Points, 0, slot.Points, 1, slot.Points.Length - 1);
            slot.Points[0] = position + rotation * new Vector3(0, 0, -radius);
            slot.TrailMesh.vertices = slot.Points;
            slot.TrailMesh.RecalculateBounds();
            bool emission = ShipFxRules.EmissionVisible(engineOff, cloaked);
            slot.Trail.SetActive(emission);
            // No typed remote throttle on the 1.2–1.5 wire Core view: no guessed 0/0.8.
            bool flame = emission && throttle.HasValue;
            slot.Sprite.SetActive(flame);
            if (!flame) return;
            float scale = (float)ShipFxRules.EngineWorldScale(radius, throttle.Value, boost, slot.Flicker.NextDouble(), slot.HullSize);
            slot.Block.SetColor("_Tint", boost ? slot.BoostColor : slot.Idle);
            slot.SpriteRenderer.SetPropertyBlock(slot.Block);
            slot.Sprite.transform.position = position + rotation * new Vector3(0, .2f * slot.HullSize, -slot.Socket);
            slot.Sprite.transform.rotation = camera.transform.rotation;
            slot.Sprite.transform.localScale = Vector3.one * scale;
            plume?.Draw(slot.Index, slot.TrailId, slot.Core, slot.Edge,
                slot.Sprite.transform.position, rotation, slot.HullSize, throttle.Value, boost, plumeTime);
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
            if (root) { root.SetActive(false); OwnedUnityResources.Release(root); }
            active.Clear();
        }
    }
}
