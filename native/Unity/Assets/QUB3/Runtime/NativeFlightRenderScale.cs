using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Pure sizing policy: reject oversized allocations rather than silently substituting
    // an incorrect displayed scale. The native window and IMGUI stay at Screen size.
    public static class NativeRenderScaleSizing
    {
        public const int MaxPixels = 18662400; // up to 5760 x 3240 (4K @ 1.5x SSAA) ARGB32+depth target at most
        public const float FixedMin = .5f, DynamicMin = .29f; // dynamic: fixed .5 x factor .6 = .3
        public static bool TrySize(int screenWidth, int screenHeight, float scale, int maxTexture,
            out int width, out int height, float minScale = FixedMin)
        {
            width = height = 0;
            if (screenWidth <= 0 || screenHeight <= 0 || maxTexture <= 0
                || float.IsNaN(scale) || float.IsInfinity(scale) || scale < minScale || scale > 1.5f)
                return false;
            double w = Math.Floor((double)screenWidth * scale + .5);
            double h = Math.Floor((double)screenHeight * scale + .5);
            if (w < 1 || h < 1 || w > maxTexture || h > maxTexture || w * h > MaxPixels)
                return false;
            width = (int)w; height = (int)h;
            return true;
        }
    }

    // Owned by NativeSettingsPanel on the NativeApp object. Borrow WorldView's exact
    // flight Camera (original pose, listener, bloom component and procedural DrawMesh).
    // That camera alone renders the 3D frame, into a bounded low-res RT only during
    // cull/render. A separate culling-free camera presents the finished image to the
    // full native window, then restores the borrowed camera's screen projection before
    // GUI, screenshot and the next input/WorldToScreenPoint sample. Never scale IMGUI.
    public sealed class NativeFlightRenderScale : MonoBehaviour
    {
        WorldView view;
        NativeApp app;
        Camera source, display;
        NativeFlightScaleCapture capture;
        NativeFlightScalePresenter presenter;
        RenderTexture target;
        float requested = 1f;
        readonly NativeDynamicResolution dyn = new NativeDynamicResolution();
        bool dynamicEnabled;
        int frameCap;
        int width, height;
        bool awaitingPresentation, presentationFailed, capturedThisFrame;
        public string Status { get; private set; } = "100% full-window native rendering.";
        public bool Active => source && target && display && display.enabled;
        public int TargetWidth => Active ? width : 0;
        public int TargetHeight => Active ? height : 0;
        public float DynamicFactor => dyn.K;
        public float EffectiveScale => NativeDynamicResolution.Effective(requested, dyn.K);

        // Menu preview is a statement about configuration, not a GPU/player pass.
        public static string ConfiguredStatus(float scale, Camera camera)
        {
            if (Mathf.Abs(scale - 1f) < .0001f) return "Full-window native 100%.";
            if (!camera) return "Fixed scale awaits a flight camera.";
            if (QualitySettings.antiAliasing > 1 && camera.allowMSAA)
                return "Unavailable with anti-aliasing on. Select the Low or Medium preset to turn it off.";
            if (!SystemInfo.supportsImageEffects || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)
                || camera.rect != new Rect(0, 0, 1, 1))
                return "Unavailable on this graphics path or non-full-screen camera.";
            if (!NativeRenderScaleSizing.TrySize(Screen.width, Screen.height, scale,
                SystemInfo.maxTextureSize, out int w, out int h))
                return "Unavailable: configured target exceeds the safe GPU budget.";
            return "Configured 3D target " + w + " x " + h + (scale > 1.0001f ? " (SSAA)" : "") + " while flying; full-window GUI "+
                Screen.width + " x " + Screen.height + ".";
        }

        public void Bind(WorldView world)
        {
            view = world;
            app = world ? world.GetComponent<NativeApp>() : null;
        }

        public void SetRequested(float scale)
        {
            scale = NativeSettings.SafeRenderScale(scale);
            if (Mathf.Abs(scale - requested) > .0001f) presentationFailed = false;
            requested = scale;
        }

        public void SetDynamic(bool enabled, int fpsCap)
        {
            dynamicEnabled = enabled;
            frameCap = fpsCap;
            if (!enabled) dyn.Reset();
        }

        void LateUpdate()
        {
            if (awaitingPresentation)
            {
                Release(); // missed presenter: never keep a low-res camera for next-frame HUD/input
                presentationFailed = true;
            }
            Camera candidate = view ? view.FlightCamera : null;
            if (candidate != source) Release();
            bool flight = candidate && candidate.isActiveAndEnabled && app && app.CurrentGame != null
                && app.CurrentGame.Playing && !app.MenuOpenForSocial && !app.SettingsOpen;
            // Raw unscaled frame time, real flight only; factor resets to 1 otherwise.
            dyn.Update(dynamicEnabled, flight, Time.unscaledDeltaTime * 1000f, frameCap);
            float scaleNow = EffectiveScale;
            if (!candidate || !candidate.isActiveAndEnabled || !app || app.CurrentGame == null
                || !app.CurrentGame.Playing || app.MenuOpenForSocial || app.SettingsOpen)
            {
                Release();
                Status = "Full-window render while paused, in menus, or outside flight.";
                return;
            }
            if (presentationFailed)
            {
                Release();
                Status = "Fixed scale unavailable: presentation skipped; source camera restored. Change scale to retry.";
                return;
            }
            if (Mathf.Abs(scaleNow - 1f) < .0001f)
            {
                Release();
                Status = "100% full-window native rendering.";
                return;
            }
            if (candidate.targetTexture != null && candidate.targetTexture != target)
            {
                Release();
                Status = "Fixed scale unavailable: another owner targets this camera.";
                return;
            }
            if (QualitySettings.antiAliasing > 1 && candidate.allowMSAA)
            {
                Release();
                Status = "Fixed scale unavailable with MSAA; select Low/Medium preset. Original camera remains intact.";
                return;
            }
            if (!SystemInfo.supportsImageEffects || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGB32)
                || candidate.rect != new Rect(0, 0, 1, 1))
            {
                Release();
                Status = "Fixed scale unavailable for this graphics path or non-full-screen flight camera.";
                return;
            }
            if (!NativeRenderScaleSizing.TrySize(Screen.width, Screen.height, scaleNow,
                SystemInfo.maxTextureSize, out int w, out int h,
                dyn.K < 1f ? NativeRenderScaleSizing.DynamicMin : NativeRenderScaleSizing.FixedMin))
            {
                Release();
                Status = "Fixed scale unavailable: target exceeds safe GPU dimensions/budget.";
                return;
            }
            if (target && (w != width || h != height || !target.IsCreated()
                || !capture || !capture.enabled || !display || !presenter || !presenter.enabled)) Release();
            if (!target && !Create(candidate, w, h)) return;
            // Display is a compositor only. Source keeps its original culling, image
            // effects, sky, cockpit, listener and positional timeline. Mono camera
            // transforms are never copied back from the compositor.
            display.depth = candidate.depth + 1f;
            Status = "Fixed 3D: " + width + " x " + height + "; window/UI: "
                + Screen.width + " x " + Screen.height + (dynamicEnabled
                    ? ". Dynamic resolution on, factor " + dyn.K.ToString("0.00") + "." : ". Dynamic resolution off.");
        }

        bool Create(Camera camera, int w, int h)
        {
            GameObject go = null;
            try
            {
                var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
                {
                    name = "QUB3 fixed-scale flight only",
                    antiAliasing = 1,
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    useMipMap = false,
                    autoGenerateMips = false,
                };
                target = rt;
                if (!rt.Create() || !rt.IsCreated())
                {
                    Release();
                    Status = "Fixed scale unavailable: could not allocate flight target.";
                    return false;
                }
#if UNITY_5_3_OR_NEWER
                var prevActive = RenderTexture.active;
                try
                {
                    RenderTexture.active = rt;
                    GL.Clear(true, true, Color.black);
                }
                finally
                {
                    RenderTexture.active = prevActive;
                }
#endif
                source = camera;
                width = w; height = h;
                capturedThisFrame = false;
                capture = camera.gameObject.AddComponent<NativeFlightScaleCapture>();
                capture.Owner = this;
                go = new GameObject("QUB3 native-window flight presentation");
                display = go.AddComponent<Camera>();
                display.clearFlags = CameraClearFlags.SolidColor;
                display.backgroundColor = Color.black;
                display.cullingMask = 0;
                display.allowHDR = false;
                display.allowMSAA = false;
                display.depth = camera.depth + 1f;
                display.rect = new Rect(0, 0, 1, 1);
                presenter = go.AddComponent<NativeFlightScalePresenter>();
                presenter.Owner = this;
                return true;
            }
            catch (Exception e)
            {
                if (go && !display) Destroy(go);
                Release();
                Status = "Fixed scale unavailable: camera target allocation failed (" + e.GetType().Name + ").";
                return false;
            }
        }

        internal void BeginRender(Camera camera)
        {
            if (!Active || camera != source || camera.targetTexture != null) return;
            capturedThisFrame = false;
            camera.targetTexture = target;
            awaitingPresentation = true;
        }

        internal void CaptureFrame(RenderTexture frameSource, RenderTexture frameDestination)
        {
            if (!Active || !target || !target.IsCreated())
            {
                Graphics.Blit(frameSource, frameDestination);
                return;
            }
            capturedThisFrame = true;
            if (frameDestination == target)
            {
                Graphics.Blit(frameSource, frameDestination);
            }
            else
            {
                // Unity Built-in Forward RP on D3D11 can ignore a targetTexture change made
                // inside OnPreCull for the current pass. Downscale the rendered frame into
                // our scaled RT explicitly so the display presenter never blits a blank black RT.
                Graphics.Blit(frameSource, target);
                Graphics.Blit(frameSource, frameDestination);
            }
        }

        internal void AbortRender(Camera camera)
        {
            if (camera && camera.targetTexture == target) camera.targetTexture = null;
            awaitingPresentation = false;
            capturedThisFrame = false;
        }

        internal void Present(RenderTexture destination) => Present(null, destination);

        internal void Present(RenderTexture sourceFallback, RenderTexture destination)
        {
            if (!Active || !awaitingPresentation)
            {
                Graphics.Blit(target && target.IsCreated() && (capturedThisFrame || sourceFallback == null)
                    ? target : sourceFallback, destination);
                return;
            }
            try
            {
                // If CaptureFrame populated target (or in offline unit tests where sourceFallback is null),
                // present the scaled RT; otherwise fall back cleanly to sourceFallback so a missed capture
                // can never overwrite the viewport with solid black.
                Graphics.Blit(target && target.IsCreated() && (capturedThisFrame || sourceFallback == null)
                    ? target : sourceFallback, destination);
            }
            finally
            {
                // The compositor's later camera pass restores the borrowed Camera
                // BEFORE IMGUI and before next-frame full-window screen projections.
                if (source && source.targetTexture == target) source.targetTexture = null;
                awaitingPresentation = false;
                capturedThisFrame = false;
            }
        }

        void Release()
        {
            if (source && source.targetTexture == target) source.targetTexture = null;
            awaitingPresentation = false;
            capturedThisFrame = false;
            if (capture) { capture.Owner = null; capture.enabled = false; Destroy(capture); }
            if (presenter) { presenter.Owner = null; presenter.enabled = false; }
            if (display) { display.enabled = false; Destroy(display.gameObject); }
            if (target) { target.Release(); Destroy(target); }
            capture = null; presenter = null; display = null; target = null; source = null;
            width = height = 0;
        }

        void OnDisable() => Release();
        void OnDestroy() => Release();
    }

    // Attach after the source camera's SelectiveBloomCandidate. OnPreCull occurs
    // after update/world projections; its OnRenderImage keeps bloom and the cockpit
    // final composite inside the scaled RT, then the later display blits it once.
    public sealed class NativeFlightScaleCapture : MonoBehaviour
    {
        internal NativeFlightRenderScale Owner;
        Camera camera;
        void Awake() => camera = GetComponent<Camera>();
        void OnPreCull() => Owner?.BeginRender(camera);
        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (Owner) Owner.CaptureFrame(source, destination);
            else Graphics.Blit(source, destination);
        }
        void OnDisable()
        {
            // Presentation skipped (shutdown/pause): never strand a borrowed RT.
            Owner?.AbortRender(camera);
        }
    }

    public sealed class NativeFlightScalePresenter : MonoBehaviour
    {
        internal NativeFlightRenderScale Owner;
        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (Owner) Owner.Present(source, destination);
            else Graphics.Blit(source, destination);
        }
    }
}
