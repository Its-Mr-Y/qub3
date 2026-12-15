using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // The browser's ring of 48 additive GLOW sprites, separate from CombatView and hulls.
    public sealed class NativeFlashPool : IDisposable
    {
        readonly GameObject root;
        readonly Mesh quad;
        readonly Material material;
        readonly MeshRenderer[] renderers = new MeshRenderer[SourceDeathParticlePolicy.FlashCapacity];
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[SourceDeathParticlePolicy.FlashCapacity];
        bool disposed;
        public NativeFlashPool()
        {
            var shader = Resources.Load<Shader>("ShipFxAdditive");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing supported original additive FX shader");
            root = new GameObject("Accepted death flash pool (48)");
            try
            {
                material = new Material(shader) { name = "Death flash radial additive" };
                material.SetFloat("_Radial", 1);
                quad = new Mesh { name = "Shared death flash quad" };
                quad.vertices = new[] { new Vector3(-.5f,-.5f), new Vector3(.5f,-.5f),
                    new Vector3(.5f,.5f), new Vector3(-.5f,.5f) };
                quad.uv = new[] { new Vector2(0,0), new Vector2(1,0), new Vector2(1,1), new Vector2(0,1) };
                quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                quad.triangles = new[] { 0,1,2, 0,2,3 };
                for (int i = 0; i < renderers.Length; i++)
                {
                    var obj = new GameObject("Accepted death flash " + i);
                    obj.transform.SetParent(root.transform, false);
                    obj.AddComponent<MeshFilter>().sharedMesh = quad;
                    var renderer = obj.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.enabled = false;
                    renderers[i] = renderer;
                    blocks[i] = new MaterialPropertyBlock();
                }
            }
            catch { Dispose(); throw; }
        }
        public void Draw(SourceDeathParticlePolicy policy, WorldView view, Camera camera)
        {
            if (disposed) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                var f = policy.GetFlash(i);
                var renderer = renderers[i];
                renderer.enabled = camera && f.Life > 0 && f.Max > 0;
                if (!renderer.enabled) continue;
                var transform = renderer.transform;
                transform.position = view.Relative(f.Position); // rebased EVERY frame, never frozen Unity coordinates
                transform.rotation = camera.transform.rotation;
                float k = Mathf.Clamp01((float)(f.Life / f.Max));
                transform.localScale = Vector3.one * (float)(f.Size * (1.3 - k * .3));
                int color = f.Color;
                var block = blocks[i];
                float r = ((color >> 16) & 255) / 255f;
                float g = ((color >> 8) & 255) / 255f;
                float b = (color & 255) / 255f;
                block.SetColor("_Tint", new Color(r * k, g * k, b * k, k));
                renderer.SetPropertyBlock(block);
            }
        }
        public void Clear()
        {
            foreach (var renderer in renderers) if (renderer) renderer.enabled = false;
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Clear();
            if (root) OwnedUnityResources.Release(root);
            if (quad) OwnedUnityResources.Release(quad);
            if (material) OwnedUnityResources.Release(material);
        }
    }
}
