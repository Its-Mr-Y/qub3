using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Self-contained source-art preview: layer27, away from the flight origin, never collection28/cockpit29.
    // Host must also exclude layer27 from its gameplay cameras; this camera renders ONLY layer27.
    public sealed class NativeLiveryPreview : MonoBehaviour
    {
        public const int PreviewLayer = 27;
        const int Width = 640, Height = 270;
        const float StageHeight = 100000f;
        GameObject stage, ship;
        Camera eye;
        RenderTexture target;
        ShipLiveryView finish;
        string activeKey;
        int renderedTurn = -1;
        int themeRevision = -1;
        public Texture PreviewTexture => ship && target ? target : null;
        public string PreviewError { get; private set; }

        static void LayerTree(Transform t)
        {
            t.gameObject.layer = PreviewLayer;
            foreach (Transform child in t) LayerTree(child);
        }
        static void Release(UnityEngine.Object item) => OwnedUnityResources.Release(item);

        void EnsureStage()
        {
            if (stage) return;
            stage = new GameObject("Owned fleet livery preview stage");
            stage.layer = PreviewLayer;
            stage.transform.SetParent(transform, false);
            stage.transform.position = Vector3.up * StageHeight; // normal cameras cannot see this origin.
            var cameraNode = new GameObject("Fleet livery camera");
            cameraNode.layer = PreviewLayer;
            cameraNode.transform.SetParent(stage.transform, false);
            eye = cameraNode.AddComponent<Camera>();
            eye.enabled = false;
            eye.cullingMask = 1 << PreviewLayer;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = NativeUiTheme.PreviewBg;
            themeRevision = NativeUiTheme.Revision;
            eye.fieldOfView = 38f;
            eye.nearClipPlane = .1f;
            eye.farClipPlane = 500f;
            eye.allowHDR = false;
            eye.allowMSAA = false;
            target = new RenderTexture(Width, Height, 16, RenderTextureFormat.ARGB32)
            {
                name = "Fleet livery preview (owned)",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            eye.targetTexture = target;
            var sky = new GameObject("Fleet preview fill");
            sky.layer = PreviewLayer;
            sky.transform.SetParent(stage.transform, false);
            var fill = sky.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.cullingMask = 1 << PreviewLayer;
            fill.shadows = LightShadows.None;
            fill.color = new Color(.75f, .85f, 1f);
            fill.intensity = 1.25f;
            fill.transform.rotation = Quaternion.LookRotation(new Vector3(-.4f, -1f, -.6f));
            var key = new GameObject("Fleet preview key");
            key.layer = PreviewLayer;
            key.transform.SetParent(stage.transform, false);
            var lamp = key.AddComponent<Light>();
            lamp.type = LightType.Directional;
            lamp.cullingMask = 1 << PreviewLayer;
            lamp.shadows = LightShadows.None;
            lamp.color = new Color(1f, .94f, .86f);
            lamp.intensity = 2.3f;
            lamp.transform.rotation = Quaternion.LookRotation(new Vector3(.4f, -1f, -.6f));
        }
        void RetireShip()
        {
            if (ship)
            {
                ship.SetActive(false); // Unity Destroy may defer until end of frame.
                Release(ship); // OwnedShipLiveryMesh releases only its per-clone mesh.
            }
            ship = null;
            finish?.Dispose(); // destroys only this preview's material instances, not source templates.
            finish = null;
            activeKey = null;
        }
        public void Show(LiveryShowroomState model, string pilotLook)
        {
            var lo = model?.PreviewLoadout;
            if (lo == null || string.IsNullOrEmpty(model.HullId)) { Hide(); return; }
            var key = lo.ToString(Newtonsoft.Json.Formatting.None) + "/" + model.SelectedId + "/" + pilotLook;
            if (activeKey == key && ship)
            {
                if (renderedTurn != model.Turn || themeRevision != NativeUiTheme.Revision)
                    Render(model.Turn);
                return;
            }
            RetireShip();
            PreviewError = null;
            try
            {
                EnsureStage();
                // Fleet liveries apply to the base hull voxel mesh; strip any active ship skin on the preview clone.
                if (model.SelectedId.Length > 0 && lo["skin"] != null) lo["skin"] = "";
                ship = OriginalArt.Ship(lo, 0, stage.transform);
                PilotArt.Apply(ship, pilotLook);
                LayerTree(ship.transform);
                if (model.SelectedId.Length > 0)
                {
                    finish = new ShipLiveryView();
                    try
                    {
                        if (!finish.Apply(ship, lo, model.SelectedId))
                            PreviewError = "Livery preview unavailable in this build; base hull shown.";
                    }
                    catch (InvalidOperationException e) when (e.Message.StartsWith("Missing original canvas livery ", StringComparison.Ordinal))
                    {
                        PreviewError = "Livery preview image unavailable in this build; base hull shown.";
                    }
                }
                activeKey = key;
                renderedTurn = -1;
                Render(model.Turn);
            }
            catch (Exception e)
            {
                PreviewError = e.Message;
                RetireShip();
            }
        }
        void Render(int turn)
        {
            if (!ship || !eye || !target) return;
            var renderers = ship.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidDataException("Original ship preview has no mesh");
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            var angle = turn * Mathf.PI / 4f - .66f;
            var vector = new Vector3(Mathf.Sin(angle), 1f, Mathf.Cos(angle)).normalized;
            float extent = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z, .5f);
            float distance = Mathf.Max(6f, extent * 1.6f / Mathf.Tan(eye.fieldOfView * Mathf.Deg2Rad * .5f));
            eye.transform.position = bounds.center + vector * distance;
            eye.transform.LookAt(bounds.center);
            if (themeRevision != NativeUiTheme.Revision)
            {
                eye.backgroundColor = NativeUiTheme.PreviewBg;
                themeRevision = NativeUiTheme.Revision;
            }
            // Ensure studio lighting globals are populated for ShipLiveryFinish even before sector lighting updates.
            var prevSunDir = Shader.GetGlobalVector("_Qub3SunDirection");
            var prevSunCol = Shader.GetGlobalColor("_Qub3SunColor");
            var prevHemiSky = Shader.GetGlobalColor("_Qub3HemiSky");
            var prevHemiGnd = Shader.GetGlobalColor("_Qub3HemiGround");
            var prevAmb = Shader.GetGlobalColor("_Qub3Ambient");
            var prevFog = Shader.GetGlobalColor("_Qub3Fog");
            Shader.SetGlobalVector("_Qub3SunDirection", new Vector3(0.45f, 0.78f, 0.43f).normalized);
            Shader.SetGlobalColor("_Qub3SunColor", new Color(1.05f, 1.0f, 0.96f, 1f));
            Shader.SetGlobalColor("_Qub3HemiSky", new Color(0.55f, 0.62f, 0.78f, 1f));
            Shader.SetGlobalColor("_Qub3HemiGround", new Color(0.24f, 0.22f, 0.34f, 1f));
            Shader.SetGlobalColor("_Qub3Ambient", new Color(0.22f, 0.22f, 0.28f, 1f));
            Shader.SetGlobalColor("_Qub3Fog", NativeUiTheme.PreviewBg);
            eye.Render(); // only while the preview changes; never enable as a gameplay camera.
            Shader.SetGlobalVector("_Qub3SunDirection", prevSunDir);
            Shader.SetGlobalColor("_Qub3SunColor", prevSunCol);
            Shader.SetGlobalColor("_Qub3HemiSky", prevHemiSky);
            Shader.SetGlobalColor("_Qub3HemiGround", prevHemiGnd);
            Shader.SetGlobalColor("_Qub3Ambient", prevAmb);
            Shader.SetGlobalColor("_Qub3Fog", prevFog);
            renderedTurn = turn;
        }
        public void Hide()
        {
            RetireShip();
            if (eye) eye.targetTexture = null;
            if (target) { target.Release(); Release(target); target = null; }
            if (stage) { stage.SetActive(false); Release(stage); stage = null; }
            eye = null;
            renderedTurn = -1;
            themeRevision = -1;
            PreviewError = null;
        }
        void OnDisable() => Hide();
        void OnDestroy() => Hide();
    }
}
