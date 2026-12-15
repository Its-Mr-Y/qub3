using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Source _partB.js switches only hull child0/body and child1/glow to the
    // same translucent additive MAT_CLOAK. Geometry, gear, template materials
    // and server authority remain untouched. No extra proxy hull or new outcome.
    public sealed class ShipSurfaceView : IDisposable
    {
        const int Capacity = 64;
        readonly Material cloak;
        readonly Dictionary<int, Binding> bindings = new Dictionary<int, Binding>();
        bool disposed;

        sealed class Binding
        {
            public RemoteShip Actor;
            public string GeometryKey;
            public int Spawn;
            public MeshRenderer Body, Glow;
            public Material[] BodyMaterials;
            public Material GlowMaterial;
        }

        public ShipSurfaceView()
        {
            var shader = Resources.Load<Shader>("ShipSurfaceCloak");
            if (!shader) throw new InvalidOperationException("Missing source cloak shader");
            cloak = new Material(shader) { name = "Original MAT_CLOAK presentation" };
            var c = OriginalArt.ColorOf("#9fd8ff");
            c.a = .16f;
            cloak.color = c;
        }

        // OriginalArt.Voxels uses 'hull body/glow'; exported garden/capital
        // templates combine the original first two material batches. Landing
        // gear is a separate child and must not be recolored as a hull surface.
        static bool TryHull(GameObject model, out MeshRenderer body, out MeshRenderer glow)
        {
            body = glow = null;
            if (!model) return false;
            var root = model.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                var renderer = child.GetComponent<MeshRenderer>();
                if (!renderer) continue;
                if (child.name.EndsWith(" body", StringComparison.Ordinal) || child.name == "Original material 0")
                    body = renderer;
                else if (child.name.EndsWith(" glow", StringComparison.Ordinal) || child.name == "Original material 1")
                    glow = renderer;
            }
            return body && glow && body != glow;
        }

        public void Draw(int id, RemoteShip actor, SectorActorVisual visual, bool cloaked)
        {
            if (disposed) return;
            if (!cloaked) { Hide(id); return; }
            if (bindings.TryGetValue(id, out var prior)
                && ReferenceEquals(prior.Actor, actor) && prior.Spawn == actor.ScopeSpawn
                && prior.GeometryKey == visual.GeometryKey && prior.Body && prior.Glow
                && visual.Model && prior.Body.transform.parent == visual.Model.transform
                && prior.Glow.transform.parent == visual.Model.transform)
                return;
            Hide(id); // identity, spawn, damage/livery remesh, or detached renderer
            if (bindings.Count >= Capacity || !TryHull(visual.Model, out var body, out var glow)) return;
            var bodyMaterials = (Material[])body.sharedMaterials.Clone();
            var entry = new Binding
            {
                Actor = actor, Spawn = actor.ScopeSpawn, GeometryKey = visual.GeometryKey,
                Body = body, Glow = glow,
                BodyMaterials = bodyMaterials, GlowMaterial = glow.sharedMaterial,
            };
            bindings.Add(id, entry);
            body.sharedMaterial = glow.sharedMaterial = cloak;
            if (bodyMaterials.Length > 0)
            {
                var cloakedMaterials = new Material[bodyMaterials.Length];
                for (int i = 0; i < cloakedMaterials.Length; i++) cloakedMaterials[i] = cloak;
                body.sharedMaterials = cloakedMaterials;
            }
        }

        public void Hide(int id)
        {
            if (!bindings.TryGetValue(id, out var binding)) return;
            bindings.Remove(id);
            if (binding.Body && binding.Body.sharedMaterial == cloak)
                binding.Body.sharedMaterials = binding.BodyMaterials;
            if (binding.Glow && binding.Glow.sharedMaterial == cloak)
                binding.Glow.sharedMaterial = binding.GlowMaterial;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            // Restore ONLY our own material overrides; never dispose cached voxel
            // meshes or the shared original Lit/Glow and exported-template materials.
            foreach (var item in bindings)
            {
                var b = item.Value;
                if (b.Body && b.Body.sharedMaterial == cloak) b.Body.sharedMaterials = b.BodyMaterials;
                if (b.Glow && b.Glow.sharedMaterial == cloak) b.Glow.sharedMaterial = b.GlowMaterial;
            }
            bindings.Clear();
            OwnedUnityResources.Release(cloak);
        }
    }
}
