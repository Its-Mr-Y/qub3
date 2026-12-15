using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // WorldView-owned built-in forward-camera image effect; remains pass-through without sources.
    // Explicit, bounded renderer registration avoids changing existing voxel materials.
    [RequireComponent(typeof(Camera))]
    public sealed class SelectiveBloomCandidate : MonoBehaviour
    {
        readonly SelectiveBloomRegistry<Renderer, Color> sources =
            new SelectiveBloomRegistry<Renderer, Color>();
        readonly List<MeshRenderer> scratchRenderers = new List<MeshRenderer>();
        readonly Dictionary<Color, Material> masks = new Dictionary<Color, Material>();
        readonly List<Color> retiredTints = new List<Color>();
        Camera flightCamera;
        Material finish;
        Shader maskShader;
        CockpitView withheldCockpit;
        public bool EnhancedGraphics { get; set; }
        public bool BloomFeature { get; set; } = true;
        public int SourceCount => sources.Count;

        public bool Register(Renderer renderer, Color tint, int submesh = 0) =>
            renderer && sources.Register(renderer, tint, submesh);

        public void Unregister(Renderer renderer) => sources.Unregister(renderer);

        public void ClearSources()
        {
            sources.Clear();
            PruneTintMaterials();
        }

        // Browser MAT_GLOW is an explicit original-art kind, not a luminance threshold.
        // OriginalArt.Load(kind == 1), Voxels(g == 1), SectorView and gate glow use
        // OriginalArt.Glow.shader; other bright/transparent/gas/cockpit shaders do not.
        static bool OriginalGlow(MeshRenderer renderer)
        {
            if (!renderer || !renderer.enabled) return false;
            var material = renderer.sharedMaterial;
            if (!material || material.shader != OriginalArt.Glow.shader
                || renderer.GetComponentInParent<CockpitView>()) return false;
            var filter = renderer.GetComponent<MeshFilter>();
            return filter && filter.sharedMesh;
        }

        // Only WorldView-owned original world/actor/gate roots may call this. The
        // native sources carry both vertex color and material _Color, as browser
        // MAT_GLOW did. Never use Shader.Find across arbitrary scene/UI renderers.
        public void RegisterOriginalGlowTree(GameObject ownedRoot)
        {
            if (!ownedRoot || !ownedRoot.activeInHierarchy) return;
            scratchRenderers.Clear();
            ownedRoot.GetComponentsInChildren(false, scratchRenderers);
            foreach (var renderer in scratchRenderers)
                if (OriginalGlow(renderer)) Register(renderer, renderer.sharedMaterial.color);
            scratchRenderers.Clear();
        }

        public void UnregisterOriginalGlowTree(GameObject ownedRoot)
        {
            if (!ownedRoot) return;
            scratchRenderers.Clear();
            ownedRoot.GetComponentsInChildren(true, scratchRenderers);
            foreach (var renderer in scratchRenderers) Unregister(renderer);
            scratchRenderers.Clear();
        }

        public void PruneSources()
        {
            // Play-mode destruction is deferred. Original ship cloaking swaps
            // enabled glow renderers to a non-glow material: retire them NOW,
            // and let WorldView re-register after the original glow returns.
            sources.Prune(renderer => renderer is MeshRenderer mesh && OriginalGlow(mesh)
                && mesh.gameObject.activeInHierarchy);
            PruneTintMaterials();
        }

        void PruneTintMaterials()
        {
            // A cached tint belongs only to currently accepted sources. Never
            // substitute another color at high scene density or after retirement.
            var inUse = sources.ActiveTints();
            retiredTints.Clear();
            foreach (var tint in masks.Keys)
                if (!inUse.Contains(tint)) retiredTints.Add(tint);
            foreach (var tint in retiredTints)
            {
                if (masks[tint]) Destroy(masks[tint]);
                masks.Remove(tint);
            }
            retiredTints.Clear();
        }

        void Awake()
        {
            flightCamera = GetComponent<Camera>();
            maskShader = Resources.Load<Shader>("Shaders/SelectiveBloomMask");
            var finishShader = Resources.Load<Shader>("Shaders/SelectiveBloomFinish");
            if (maskShader && finishShader)
                finish = new Material(finishShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        bool Supported() => flightCamera && flightCamera.renderingPath != RenderingPath.DeferredShading
            && SystemInfo.supportsImageEffects && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth)
            && finish && maskShader;

        void RestoreCockpit()
        {
            if (withheldCockpit) withheldCockpit.RestoreAfterComposite();
            withheldCockpit = null;
        }

        void OnPreCull()
        {
            RestoreCockpit(); // no stale hidden cockpit across a dropped image-effect callback
            // Built-in forward opaque depth is available before OnRenderImage.
            // Preserve any other owner's bits when the visual feature turns off.
            if (!flightCamera || !SelectiveBloomPolicy.NeedsSceneDepth(EnhancedGraphics,
                BloomFeature, Supported(), sources.Count)) return;
            flightCamera.depthTextureMode |= DepthTextureMode.Depth;
            // Browser COCK.visible=false for world base and mask. Withhold only the
            // known cockpit renderers BEFORE the main camera base/transparent pass.
            var cockpit = flightCamera.GetComponent<CockpitView>();
            if (cockpit && cockpit.WithholdForComposite()) withheldCockpit = cockpit;
        }

        void CompositeCockpit(RenderTexture destination)
        {
            var cockpit = withheldCockpit;
            if (!cockpit) return;
            cockpit.RestoreAfterComposite();
            var prevActive = RenderTexture.active;
            try
            {
                using (var commands = new CommandBuffer { name = "QUB3 original cockpit after bloom composite" })
                {
                    commands.SetRenderTarget(destination
                        ? new RenderTargetIdentifier(destination)
                        : new RenderTargetIdentifier(BuiltinRenderTextureType.CameraTarget));
                    commands.ClearRenderTarget(true, false, Color.clear); // browser clearDepth, preserve composite color
                    // Target already holds the screen-oriented image produced by Graphics.Blit;
                    // renderIntoTexture=false matches that orientation without inverting Y on D3D11.
                    commands.SetViewProjectionMatrices(flightCamera.worldToCameraMatrix,
                        GL.GetGPUProjectionMatrix(flightCamera.projectionMatrix, false));
                    for (int i = 0; i < cockpit.OverlayRendererCount; i++)
                    {
                        var renderer = cockpit.OverlayRenderer(i);
                        if (!renderer) continue;
                        var mesh = cockpit.OverlayMesh(i);
                        if (mesh) commands.DrawMesh(mesh, renderer.localToWorldMatrix, renderer.sharedMaterial, 0, 0);
                        else commands.DrawRenderer(renderer, renderer.sharedMaterial);
                    }
                    Graphics.ExecuteCommandBuffer(commands);
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
                withheldCockpit = null;
            }
        }

        Material Mask(Color tint)
        {
            if (!masks.TryGetValue(tint, out var material))
            {
                material = new Material(maskShader) { hideFlags = HideFlags.HideAndDontSave };
                material.SetColor("_Color", tint);
                masks.Add(tint, material);
            }
            return material;
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            // Graphics.ExecuteCommandBuffer cannot bind BuiltinRenderTextureType.CameraTarget
            // when destination is null (direct backbuffer on D3D11). Stage into a depth-backed
            // temporary RenderTexture whenever a withheld cockpit must be composited after bloom.
            RenderTexture staged = null;
            RenderTexture target = destination;
            try
            {
                if (withheldCockpit && (!target || target.depth == 0))
                {
                    staged = RenderTexture.GetTemporary(source.width, source.height, 16, source.format);
                    target = staged;
                }
                bool supported = Supported() && (flightCamera.depthTextureMode & DepthTextureMode.Depth) != 0;
                if (!SelectiveBloomPolicy.Active(EnhancedGraphics, BloomFeature, supported) || sources.Count == 0)
                {
                    Graphics.Blit(source, target);
                    // Settings/support/depth can change after OnPreCull withheld
                    // this camera's cockpit. Restore its pixels atop the unchanged
                    // pass-through; ordinary Off/zero-source never withholds it.
                    if (withheldCockpit) CompositeCockpit(target);
                    if (staged) Graphics.Blit(staged, destination);
                    return;
                }
                RenderBloom(source, target);
                CompositeCockpit(target); // browser draws cockpit AFTER bloom composite
                if (staged) Graphics.Blit(staged, destination);
            }
            finally
            {
                if (staged) RenderTexture.ReleaseTemporary(staged);
                RestoreCockpit();
            }
        }

        void RenderBloom(RenderTexture source, RenderTexture destination)
        {
            SelectiveBloomPolicy.MaskSize(source.width, source.height, out int width, out int height);
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            RenderTexture mask = null, horizontal = null, vertical = null;
            try
            {
                mask = RenderTexture.GetTemporary(width, height, 16, format);
                horizontal = RenderTexture.GetTemporary(width, height, 0, format);
                vertical = RenderTexture.GetTemporary(width, height, 0, format);
                using (var commands = new CommandBuffer { name = "QUB3 explicit selective bloom mask" })
                {
                    commands.SetRenderTarget(mask);
                    commands.ClearRenderTarget(true, true, Color.black);
                    // Match Graphics.Blit orientation on D3D11 (renderIntoTexture=false)
                    // without inverting Y or misaligning _CameraDepthTexture.
                    commands.SetViewProjectionMatrices(flightCamera.worldToCameraMatrix,
                        GL.GetGPUProjectionMatrix(flightCamera.projectionMatrix, false));
                    foreach (var item in sources.Entries)
                        if (item.Renderer && item.Renderer.enabled && item.Renderer.gameObject.activeInHierarchy)
                            commands.DrawRenderer(item.Renderer, Mask(item.Tint), item.Submesh);
                    Graphics.ExecuteCommandBuffer(commands);
                }
                finish.SetVector("_Axis", new Vector4(1f / width, 0, 0, 0));
                Graphics.Blit(mask, horizontal, finish, 0);
                finish.SetVector("_Axis", new Vector4(0, 1f / height, 0, 0));
                Graphics.Blit(horizontal, vertical, finish, 0);
                finish.SetTexture("_GlowTex", vertical);
                finish.SetFloat("_Strength", SelectiveBloomPolicy.Strength);
                Graphics.Blit(source, destination, finish, 1);
                finish.SetTexture("_GlowTex", null);
            }
            finally
            {
                if (mask) RenderTexture.ReleaseTemporary(mask);
                if (horizontal) RenderTexture.ReleaseTemporary(horizontal);
                if (vertical) RenderTexture.ReleaseTemporary(vertical);
            }
        }

        void OnDisable() => RestoreCockpit();

        void OnDestroy()
        {
            RestoreCockpit();
            ClearSources();
            scratchRenderers.Clear();
            retiredTints.Clear();
            foreach (var material in masks.Values) if (material) Destroy(material);
            masks.Clear();
            if (finish) Destroy(finish);
        }
    }
}
