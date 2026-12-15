using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Explicit view-owned proxy, not part of the immutable source hull mesh.
    public sealed class ShipShieldProxy : MonoBehaviour
    {
        public SectorActorVisual Owner { get; internal set; }
    }

    // Source _visualfx.js visualShipEffects / visualCombatSync (enhanced combat mode).
    // Draw only already-admitted visible actors; there is no synthetic hit point or damage.
    public sealed class ShipShieldView : IDisposable
    {
        const int Capacity = 64;
        readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>();
        readonly Mesh sphere;
        readonly Material material;
        bool disposed;

        sealed class Slot
        {
            public RemoteShip Actor;
            public int Spawn;
            public string Geometry;
            public GameObject Object;
            public bool On, Localized;
            public Vector3 Hit;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
            public readonly ShipShieldPulse Pulse = new ShipShieldPulse();
        }

        public ShipShieldView()
        {
            var shader = Resources.Load<Shader>("ShipShieldRipple");
            if (!shader) throw new InvalidOperationException("Missing source shield ripple shader");
            material = new Material(shader) { name = "Original enhanced shield impact" };
            try { sphere = BuildSphere(); }
            catch { OwnedUnityResources.Release(material); throw; }
        }

        // Three.SphereGeometry(1,32,20) positions. Source fx.shield is at the
        // body geometry's local bounding-box center and scale=size*.6.
        static Mesh BuildSphere()
        {
            const int width = 32, height = 20;
            var vertices = new Vector3[(width + 1) * (height + 1)];
            var normals = new Vector3[vertices.Length];
            var indices = new List<int>(width * height * 6);
            for (int y = 0; y <= height; y++)
            for (int x = 0; x <= width; x++)
            {
                float theta = Mathf.PI * y / height, phi = 2 * Mathf.PI * x / width;
                // Three's x=-cos(phi)*sin(theta), z=+sin(phi)*sin(theta);
                // OriginalArt reflects +Z for Unity, preserving the 32x20 seam.
                var p = new Vector3(-Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta),
                    -Mathf.Sin(theta) * Mathf.Sin(phi));
                int i = y * (width + 1) + x;
                vertices[i] = p;
                normals[i] = p;
            }
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int a = y * (width + 1) + x, b = a + width + 1;
                if (y != 0) { indices.Add(a); indices.Add(a + 1); indices.Add(b); }
                if (y != height - 1) { indices.Add(a + 1); indices.Add(b + 1); indices.Add(b); }
            }
            var mesh = new Mesh { name = "Shared source 32x20 shield sphere" };
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static bool TryBody(SectorActorVisual visual, out Mesh body)
        {
            body = null;
            if (!visual || !visual.Model) return false;
            foreach (Transform child in visual.Model.transform)
            {
                if (child.name.EndsWith(" body", StringComparison.Ordinal) || child.name == "Original material 0")
                {
                    var filter = child.GetComponent<MeshFilter>();
                    body = filter ? filter.sharedMesh : null;
                    return body && body.vertexCount != 0;
                }
            }
            return false;
        }

        public void Draw(int id, RemoteShip actor, SectorActorVisual visual,
            bool effectsVisible, double now, Camera camera)
        {
            if (disposed || actor == null || visual == null || !visual.Model) { Hide(id); return; }
            Mesh body = null;
            bool on = effectsVisible && actor.HudShield.HasValue && actor.HudShield.Value >= 0
                && camera && TryBody(visual, out body)
                && (visual.transform.position - camera.transform.position).sqrMagnitude < 1440000f;
            if (!slots.TryGetValue(id, out var slot))
            {
                if (!on || slots.Count >= Capacity) return; // browser creates FX only while enabled
                var bounds = body.bounds;
                if (bounds.size.x <= 0 || bounds.size.y <= 0 || bounds.size.z <= 0) return;
                slot = new Slot { Actor = actor, Spawn = actor.ScopeSpawn, Geometry = visual.GeometryKey };
                var obj = new GameObject("Original shield impact", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(visual.Model.transform, false);
                obj.AddComponent<ShipShieldProxy>().Owner = visual;
                obj.transform.localPosition = bounds.center;
                obj.transform.localScale = bounds.size * .6f;
                obj.GetComponent<MeshFilter>().sharedMesh = sphere;
                var renderer = obj.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                obj.SetActive(false);
                slot.Object = obj;
                slots.Add(id, slot);
            }
            else if (!ReferenceEquals(slot.Actor, actor) || slot.Spawn != actor.ScopeSpawn
                || slot.Geometry != visual.GeometryKey || !slot.Object
                || slot.Object.transform.parent != visual.Model.transform)
            {
                Hide(id); // new life/remesh cannot inherit a prior shield drop
                Draw(id, actor, visual, effectsVisible, now, camera);
                return;
            }
            // WorldView already gated typed flags/sampled P/Q/V, death, own cockpit,
            // enemy hidden and cloak. Unknown shield never becomes a fabricated zero.
            slot.On = on;
            if (slot.Pulse.Observe(now, actor.HudShield, on)) slot.Localized = false; // no known point
            float age = (float)slot.Pulse.Age(now);
            slot.Object.SetActive(on && age < 1);
            if (!slot.Object.activeSelf) return;
            var block = slot.Block;
            block.SetFloat("_Age", age);
            block.SetFloat("_Localized", slot.Localized ? 1 : 0); // a drop alone has no hit point
            if (slot.Localized) block.SetVector("_Hit", slot.Hit);
            slot.Object.GetComponent<MeshRenderer>().SetPropertyBlock(block);
        }

        // Source visualImpact(hit, b.p): ripple from where a visible bolt met a shielded ship.
        public void Impact(int id, Vector3 world, double now)
        {
            if (disposed || !slots.TryGetValue(id, out var slot) || !slot.On || !slot.Object
                || !(slot.Actor.HudShield > 0)) return;
            slot.Hit = slot.Object.transform.InverseTransformPoint(world).normalized;
            slot.Localized = true;
            slot.Pulse.Impact(now);
        }

        // Source setVisualMode discards prior pulses and baselines all current shields.
        // Hide immediately on toggle; the next typed draw supplies a fresh baseline.
        public void ModeChanged()
        {
            foreach (var id in new List<int>(slots.Keys)) Hide(id);
        }

        public void Hide(int id)
        {
            if (!slots.TryGetValue(id, out var slot)) return;
            slots.Remove(id);
            if (slot.Object) { slot.Object.SetActive(false); OwnedUnityResources.Release(slot.Object); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (var slot in slots.Values)
                if (slot.Object) { slot.Object.SetActive(false); OwnedUnityResources.Release(slot.Object); }
            slots.Clear();
            OwnedUnityResources.Release(sphere);
            OwnedUnityResources.Release(material);
        }
    }
}
