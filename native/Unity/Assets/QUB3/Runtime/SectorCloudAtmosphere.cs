using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Host-owned material forwarding only; the base shader, authored cloud puffs, texture and
    // per-puff MaterialPropertyBlock colors remain under SectorClouds ownership.
    public interface ISectorCloudAtmosphereTarget
    {
        bool HasCloudSprites { get; }
        Material OriginalCloudMaterial { get; }
        // Null restores the exact original material. Never destroy or edit it here.
        void ForwardAtmosphereMaterial(Material replacement);
    }

    public sealed class SectorCloudAtmosphere : IDisposable
    {
        ISectorCloudAtmosphereTarget target;
        Material overlay, baseSource;
        bool forwarded;
        public bool Active => forwarded;
        public bool HasOwnedClone => overlay != null;

        // visualSeconds is the original G.t/visualTime coordinate, supplied by the visual host.
        // No EnhancedGraphics fallback: this feature requires VIS.active && features.atmosphere.
        public void Sync(ISectorCloudAtmosphereTarget scene, bool visualActive,
            bool atmosphereFeature, double visualSeconds)
        {
            if (!ReferenceEquals(target, scene))
            {
                Clear();
                target = scene;
            }
            if (target == null || !target.HasCloudSprites || !visualActive || !atmosphereFeature
                || double.IsNaN(visualSeconds) || double.IsInfinity(visualSeconds)
                || Math.Abs(visualSeconds) > float.MaxValue)
            {
                Restore();
                return;
            }
            Material source = target.OriginalCloudMaterial;
            if (!source) { Restore(); return; }
            if (!ReferenceEquals(source, baseSource)) { Restore(); baseSource = source; }
            if (!overlay)
            {
                Shader shader = Resources.Load<Shader>("Shaders/SectorCloudAtmosphere");
                if (!shader) { Restore(); return; } // Optional shader cannot prevent a world from rendering.
                overlay = new Material(shader) { name = "Owned optional source gas atmosphere" };
                // Read the original GLOW only. Do not clone/edit its shared source material or texture.
                overlay.SetTexture("_MainTex", source.GetTexture("_MainTex"));
                overlay.SetColor("_Color", source.GetColor("_Color"));
                overlay.renderQueue = source.renderQueue;
            }
            overlay.SetFloat("_VisualTime", (float)visualSeconds);
            if (!forwarded)
            {
                target.ForwardAtmosphereMaterial(overlay);
                forwarded = true;
            }
        }

        void Restore()
        {
            if (forwarded && target != null) target.ForwardAtmosphereMaterial(null);
            forwarded = false;
            if (overlay) OwnedUnityResources.Release(overlay);
            overlay = null;
            baseSource = null;
        }
        public void Clear()
        {
            Restore(); // Return every puff to its original shader BEFORE releasing our clone.
            target = null;
        }
        public void Dispose() => Clear();
    }
}
