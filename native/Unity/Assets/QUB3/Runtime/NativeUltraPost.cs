using UnityEngine;

namespace Qub3.UnityClient
{
    // Single-frame zero-history GPU HDR bloom + depth-aware SSAO/SSR/god-rays + ACES filmic post-process
    // for High, Ultra, and Cinematic tiers.
    // Attached to FlightCamera BEFORE SelectiveBloomCandidate so cockpit panels & glass stay crisp.
    [RequireComponent(typeof(Camera))]
    public sealed class NativeUltraPost : MonoBehaviour
    {
        const int MaxMips = 4;

        static readonly int ThresholdId = Shader.PropertyToID("_Threshold");
        static readonly int KneeId = Shader.PropertyToID("_Knee");
        static readonly int BloomIntensityId = Shader.PropertyToID("_BloomIntensity");
        static readonly int AnamorphicId = Shader.PropertyToID("_Anamorphic");
        static readonly int ScatterId = Shader.PropertyToID("_Scatter");
        static readonly int ToneStrengthId = Shader.PropertyToID("_ToneStrength");
        static readonly int SaturationId = Shader.PropertyToID("_Saturation");
        static readonly int VignetteId = Shader.PropertyToID("_Vignette");
        static readonly int SsrStrengthId = Shader.PropertyToID("_SsrStrength");
        static readonly int SsaoStrengthId = Shader.PropertyToID("_SsaoStrength");
        static readonly int GodRayStrengthId = Shader.PropertyToID("_GodRayStrength");
        static readonly int ChromaticStrengthId = Shader.PropertyToID("_ChromaticStrength");
        static readonly int SunScreenPosId = Shader.PropertyToID("_SunScreenPos");
        static readonly int SunDirectionGlobalId = Shader.PropertyToID("_Qub3SunDirection");
        static readonly int BlendTexId = Shader.PropertyToID("_BlendTex");
        static readonly int BloomTexId = Shader.PropertyToID("_BloomTex");

        static readonly Vector3 FallbackSunDirection = new Vector3(0.6f, 0.7f, 0.4f).normalized;

        readonly RenderTexture[] downMips = new RenderTexture[MaxMips];
        readonly RenderTexture[] upMips = new RenderTexture[MaxMips];

        Camera flightCamera;
        Material material;

        bool enhancedGraphics;
        bool bloomFeature = true;
        bool visualSsr = true;
        bool visualSsao = true;
        bool visualGodRays = true;
        bool visualLensFx = true;
        int qualityLevel = 3; // 0=Low, 1=Medium, 2=High, 3=Ultra, 4=Cinematic
        bool renderScaleActive;

        public bool EnhancedGraphics
        {
            get => enhancedGraphics;
            set
            {
                if (enhancedGraphics == value) return;
                enhancedGraphics = value;
                UpdateHdrState();
            }
        }

        public bool BloomFeature
        {
            get => bloomFeature;
            set => bloomFeature = value;
        }

        public bool VisualSsr
        {
            get => visualSsr;
            set
            {
                if (visualSsr == value) return;
                visualSsr = value;
                UpdateHdrState();
            }
        }

        public bool VisualSsao
        {
            get => visualSsao;
            set
            {
                if (visualSsao == value) return;
                visualSsao = value;
                UpdateHdrState();
            }
        }

        public bool VisualGodRays
        {
            get => visualGodRays;
            set
            {
                if (visualGodRays == value) return;
                visualGodRays = value;
                UpdateHdrState();
            }
        }

        public bool VisualLensFx
        {
            get => visualLensFx;
            set => visualLensFx = value;
        }

        public int QualityLevel
        {
            get => qualityLevel;
            set
            {
                if (qualityLevel == value) return;
                qualityLevel = value;
                UpdateHdrState();
            }
        }

        public bool RenderScaleActive
        {
            get => renderScaleActive;
            set
            {
                if (renderScaleActive == value) return;
                renderScaleActive = value;
                UpdateHdrState();
            }
        }

        void Awake()
        {
            flightCamera = GetComponent<Camera>();
            EnsureMaterial();
            UpdateHdrState();
        }

        void OnEnable()
        {
            if (!flightCamera) flightCamera = GetComponent<Camera>();
            EnsureMaterial();
            UpdateHdrState();
        }

        void OnPreCull() => UpdateHdrState();

        public void UpdateHdrState()
        {
            if (!flightCamera) flightCamera = GetComponent<Camera>();
            if (!flightCamera) return;
            // Keep allowHDR disabled whenever offscreen RenderScale (<1x or SSAA >1x) is active
            // so ARGB32 scaled RTs never produce black screens on D3D11 or Metal.
            bool allowHdr = enabled && gameObject.activeInHierarchy
                && enhancedGraphics && qualityLevel >= 2 && !renderScaleActive
                && flightCamera.targetTexture == null
                && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            flightCamera.allowHDR = allowHdr;

            bool needDepth = enabled && gameObject.activeInHierarchy
                && enhancedGraphics && qualityLevel >= 2
                && (visualSsao || (qualityLevel >= 3 && (visualSsr || visualGodRays)));
            if (needDepth)
                flightCamera.depthTextureMode |= DepthTextureMode.Depth;
            else
                flightCamera.depthTextureMode &= ~DepthTextureMode.Depth;
        }

        void EnsureMaterial()
        {
            if (material) return;
            var shader = Resources.Load<Shader>("Shaders/UltraPostProcess");
            if (shader && shader.isSupported)
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        Vector4 ComputeSunScreenPos()
        {
            if (!flightCamera)
                return new Vector4(0.5f, 0.5f, 0.45f, 0f);
            Vector4 rawDir = Shader.GetGlobalVector(SunDirectionGlobalId);
            Vector3 sunDir = new Vector3(rawDir.x, rawDir.y, rawDir.z);
            if (sunDir.sqrMagnitude < 1e-4f)
                sunDir = FallbackSunDirection;
            else
                sunDir.Normalize();

            float facing = Vector3.Dot(flightCamera.transform.forward, sunDir);
            float sunVis = Mathf.Clamp01((facing + 0.15f) / 0.55f);
            Vector3 vp = flightCamera.WorldToViewportPoint(flightCamera.transform.position + sunDir * 5000f);
            float clampedX = Mathf.Clamp(vp.x, -0.25f, 1.25f);
            float clampedY = Mathf.Clamp(vp.y, -0.25f, 1.25f);
            if (float.IsNaN(clampedX) || float.IsInfinity(clampedX)) clampedX = 0.5f;
            if (float.IsNaN(clampedY) || float.IsInfinity(clampedY)) clampedY = 0.5f;

            // Smoothly fall back toward screen center when facing away from the sun so
            // bright Hub neon signs and jump gates still project subtle volumetric shafts.
            float ox = Mathf.Lerp(0.5f, clampedX, sunVis);
            float oy = Mathf.Lerp(0.5f, clampedY, sunVis);
            float weight = Mathf.Lerp(0.45f, 1.0f, sunVis);
            return new Vector4(ox, oy, weight, 0f);
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            bool anyExtraFx = visualSsao || (qualityLevel >= 3 && (visualSsr || visualGodRays || visualLensFx));
            if (!enhancedGraphics || qualityLevel < 2 || (!bloomFeature && !anyExtraFx) || !material
                || !SystemInfo.supportsImageEffects || !source || source.width < 1 || source.height < 1)
            {
                Graphics.Blit(source, destination);
                return;
            }

            bool ultra = qualityLevel >= 3;
            bool cinematic = qualityLevel >= 4;
            bool runBloomChain = bloomFeature || (ultra && (visualGodRays || visualLensFx));
            int mipCount = ultra ? 4 : 3;

            float anamorphic = (visualLensFx && ultra) ? (cinematic ? 0.42f : 0.28f) : 0f;
            float chromatic = (visualLensFx && ultra) ? (cinematic ? 0.0042f : 0.0022f) : 0f;
            float ssao = visualSsao ? (cinematic ? 0.42f : ultra ? 0.32f : 0.20f) : 0f;
            float ssr = (visualSsr && ultra) ? (cinematic ? 0.38f : 0.26f) : 0f;
            float godRays = (visualGodRays && ultra) ? (cinematic ? 0.34f : 0.22f) : 0f;

            material.SetFloat(ThresholdId, cinematic ? 0.76f : ultra ? 0.80f : 0.88f);
            material.SetFloat(KneeId, cinematic ? 0.45f : ultra ? 0.42f : 0.35f);
            material.SetFloat(BloomIntensityId, !bloomFeature ? 0f : (cinematic ? 0.54f : ultra ? 0.48f : 0.24f));
            material.SetFloat(AnamorphicId, anamorphic);
            material.SetFloat(ScatterId, cinematic ? 0.72f : ultra ? 0.68f : 0.62f);
            material.SetFloat(ToneStrengthId, cinematic ? 0.54f : ultra ? 0.48f : 0.26f);
            material.SetFloat(SaturationId, cinematic ? 1.09f : ultra ? 1.06f : 1.02f);
            material.SetFloat(VignetteId, cinematic ? 0.15f : ultra ? 0.13f : 0.06f);
            material.SetFloat(SsrStrengthId, ssr);
            material.SetFloat(SsaoStrengthId, ssao);
            material.SetFloat(GodRayStrengthId, godRays);
            material.SetFloat(ChromaticStrengthId, chromatic);
            material.SetVector(SunScreenPosId, godRays > 0.001f ? ComputeSunScreenPos() : Vector4.zero);

            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)
                ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;

            try
            {
                Texture bloomTex = Texture2D.blackTexture;
                if (runBloomChain)
                {
                    int w = source.width;
                    int h = source.height;
                    for (int i = 0; i < mipCount; i++)
                    {
                        w = Mathf.Max(1, w >> 1);
                        h = Mathf.Max(1, h >> 1);
                        var rt = RenderTexture.GetTemporary(w, h, 0, format);
                        rt.filterMode = FilterMode.Bilinear;
                        rt.wrapMode = TextureWrapMode.Clamp;
                        downMips[i] = rt;
                        Graphics.Blit(i == 0 ? source : downMips[i - 1], rt, material, i == 0 ? 0 : 1);
                    }

                    RenderTexture bloom = downMips[mipCount - 1];
                    for (int i = mipCount - 2; i >= 0; i--)
                    {
                        var finer = downMips[i];
                        var up = RenderTexture.GetTemporary(finer.width, finer.height, 0, format);
                        up.filterMode = FilterMode.Bilinear;
                        up.wrapMode = TextureWrapMode.Clamp;
                        upMips[i] = up;
                        material.SetTexture(BlendTexId, finer);
                        Graphics.Blit(bloom, up, material, 2);
                        bloom = up;
                    }
                    bloomTex = bloom;
                }

                material.SetTexture(BlendTexId, null);
                material.SetTexture(BloomTexId, bloomTex);
                Graphics.Blit(source, destination, material, 3);
            }
            finally
            {
                material.SetTexture(BlendTexId, null);
                material.SetTexture(BloomTexId, null);
                for (int i = 0; i < MaxMips; i++)
                {
                    if (downMips[i])
                    {
                        RenderTexture.ReleaseTemporary(downMips[i]);
                        downMips[i] = null;
                    }
                    if (upMips[i])
                    {
                        RenderTexture.ReleaseTemporary(upMips[i]);
                        upMips[i] = null;
                    }
                }
            }
        }

        void OnDisable()
        {
            if (flightCamera)
            {
                flightCamera.allowHDR = false;
                flightCamera.depthTextureMode &= ~DepthTextureMode.Depth;
            }
        }

        void OnDestroy()
        {
            if (flightCamera)
            {
                flightCamera.allowHDR = false;
                flightCamera.depthTextureMode &= ~DepthTextureMode.Depth;
            }
            if (material)
            {
                material.SetTexture(BlendTexId, null);
                material.SetTexture(BloomTexId, null);
                OwnedUnityResources.Release(material);
                material = null;
            }
        }
    }
}
