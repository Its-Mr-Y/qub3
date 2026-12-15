using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Standalone browser GLOW sprite: NEVER shares the impact shield material or
    // modifies hull stats, targeting, cloak, authoritative protection or server state.
    public sealed class NativeSpawnProtection : IDisposable
    {
        const int Capacity = 64;
        sealed class Slot
        {
            public RemoteShip Actor;
            public int Spawn;
            public GameObject Object;
            public MeshRenderer Renderer;
            public readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        }
        readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>();
        readonly Mesh quad;
        readonly Material glow;
        bool disposed;

        public NativeSpawnProtection()
        {
            var shader = Resources.Load<Shader>("ShipFxAdditive");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing original radial additive shader");
            glow = new Material(shader) { name = "Original spawn-protection shimmer" };
            try
            {
                glow.SetFloat("_Radial", 1);
                quad = new Mesh { name = "Source 5ff7ff shimmer sprite" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                    new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0),
                    new Vector2(1, 1), new Vector2(0, 1) };
                quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            }
            catch { OwnedUnityResources.Release(quad); OwnedUnityResources.Release(glow); throw; }
        }

        public void Draw(int id, RemoteShip actor, int spawn, SpawnProtectionPresentation.Frame frame,
            Vector3 position, Camera camera)
        {
            if (disposed || !frame.Visible || actor == null || !camera
                || frame.Radius <= 0 || frame.Opacity <= 0) { Hide(id); return; }
            if (!slots.TryGetValue(id, out Slot slot))
            {
                if (slots.Count >= Capacity) return; // no eviction of another actor's sprite
                var obj = new GameObject("Scoped spawn shimmer", typeof(MeshFilter), typeof(MeshRenderer));
                try
                {
                    obj.GetComponent<MeshFilter>().sharedMesh = quad;
                    var renderer = obj.GetComponent<MeshRenderer>();
                    renderer.sharedMaterial = glow;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    slot = new Slot { Actor = actor, Spawn = spawn, Object = obj, Renderer = renderer };
                    slots.Add(id, slot);
                }
                catch { obj.SetActive(false); OwnedUnityResources.Release(obj); throw; }
            }
            else if (!ReferenceEquals(slot.Actor, actor) || slot.Spawn != spawn)
            {
                // Numeric id reuse or respawn cannot reuse the previous sprite's ownership.
                Remove(id);
                Draw(id, actor, spawn, frame, position, camera);
                return;
            }
            double alpha = Math.Max(0, Math.Min(1, frame.Opacity));
            // Blend One One ignores source alpha; pre-multiply RGB to reproduce
            // SpriteMaterial.opacity * source 0x5ff7ff on existing radial falloff.
            slot.Block.SetColor("_Tint", new Color((float)(95d / 255 * alpha),
                (float)(247d / 255 * alpha), (float)alpha, (float)alpha));
            slot.Renderer.SetPropertyBlock(slot.Block);
            slot.Object.transform.position = position;
            slot.Object.transform.rotation = camera.transform.rotation;
            slot.Object.transform.localScale = Vector3.one * (float)frame.Radius;
            slot.Object.SetActive(true);
        }

        public void Hide(int id)
        {
            if (slots.TryGetValue(id, out Slot slot) && slot.Object)
                slot.Object.SetActive(false);
        }
        public void Remove(int id)
        {
            if (!slots.TryGetValue(id, out Slot slot)) return;
            slots.Remove(id);
            if (slot.Object) { slot.Object.SetActive(false); OwnedUnityResources.Release(slot.Object); }
        }
        public void Clear()
        {
            foreach (int id in new List<int>(slots.Keys)) Remove(id);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            foreach (int id in new List<int>(slots.Keys)) Remove(id);
            OwnedUnityResources.Release(quad);
            OwnedUnityResources.Release(glow);
        }
    }
}
