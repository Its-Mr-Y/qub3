using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // A still of the actual cockpit art. The stage shares the existing isolated showroom
    // layer, but is active only during a synchronous render, never during a flight frame.
    public sealed class NativePilotPreview : IDisposable
    {
        const int Layer = NativeLiveryPreview.PreviewLayer;
        GameObject stage, model;
        Camera eye;
        RenderTexture target;
        string key, failed;
        int angle, revision;

        public Texture Show(string id, bool dashboard, int turn)
        {
            if (id == failed) return null;
            try
            {
                if (!stage) CreateStage();
                if (!model || id != key)
                {
                    if (model) model.SetActive(false);
                    OwnedUnityResources.Release(model);
                    model = dashboard ? DashboardArt.Build(stage.transform, id) : PilotArt.Build(stage.transform, id);
                    if (!model) throw new InvalidOperationException("Pilot preview missing model");
                    foreach (var node in model.GetComponentsInChildren<Transform>(true))
                        node.gameObject.layer = Layer;
                    key = id;
                    revision = -1;
                }
                if (angle != turn || revision != NativeUiTheme.Revision || !target.IsCreated())
                {
                    stage.SetActive(true);
                    Render(turn);
                    stage.SetActive(false);
                    revision = NativeUiTheme.Revision;
                    angle = turn;
                }
                return target;
            }
            catch (Exception e)
            {
                // Missing art or render support must never strand the account on this screen.
                Debug.LogWarning("Pilot preview unavailable: " + e.Message);
                Dispose();
                failed = id;
                return null;
            }
        }

        void CreateStage()
        {
            stage = new GameObject("Pilot portrait studio");
            stage.transform.position = Vector3.up * 4096f;
            stage.SetActive(false);
            eye = new GameObject("Portrait camera").AddComponent<Camera>();
            eye.enabled = false;
            eye.transform.SetParent(stage.transform, false);
            eye.cullingMask = 1 << Layer;
            eye.useOcclusionCulling = false;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.orthographic = true;
            eye.aspect = 1f;
            eye.nearClipPlane = .01f;
            eye.farClipPlane = 32f;
            eye.allowHDR = eye.allowMSAA = false;
            target = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32)
            {
                name = "Pilot portrait", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            eye.targetTexture = target;
        }

        void Render(int turn)
        {
            if (!target.IsCreated() && !target.Create()) throw new InvalidOperationException("No portrait texture");
            eye.backgroundColor = NativeUiTheme.PreviewBg;
            // Front is +Z. Project renderer bounds onto the camera axes so the full silhouette,
            // including antennae, fins or flukes, stays inside the frame at every turn.
            var orbit = Quaternion.Euler(-9, 15 + turn * 15, 0);
            var view = orbit * Vector3.forward;
            var right = orbit * Vector3.right;
            var up = orbit * Vector3.up;
            var bounds = new Bounds();
            bool first = true;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                var b = renderer.bounds;
                if (first) bounds = b;
                else bounds.Encapsulate(b);
                first = false;
            }
            if (first) throw new InvalidOperationException("No portrait renderers");
            var e = bounds.extents;
            float Radius(Vector3 axis) => Mathf.Abs(axis.x) * e.x + Mathf.Abs(axis.y) * e.y + Mathf.Abs(axis.z) * e.z;
            eye.orthographicSize = Mathf.Max(.05f, Mathf.Max(Radius(right), Radius(up)) * 1.08f);
            eye.transform.position = bounds.center + view * (2f + e.magnitude);
            eye.transform.LookAt(bounds.center, up);

            // VoxelLit and CreatureLit use QUB3 shader globals, not Unity lights. There may be
            // no sector sun yet. Keep this studio light local even if a render callback fails.
            var sun = Shader.GetGlobalVector("_Qub3SunDirection");
            var colour = Shader.GetGlobalColor("_Qub3SunColor");
            var sky = Shader.GetGlobalColor("_Qub3HemiSky");
            var ground = Shader.GetGlobalColor("_Qub3HemiGround");
            var ambient = Shader.GetGlobalColor("_Qub3Ambient");
            var active = RenderTexture.active;
            try
            {
                Shader.SetGlobalVector("_Qub3SunDirection", (view * .58f + up * .73f - right * .4f).normalized);
                Shader.SetGlobalColor("_Qub3SunColor", new Color(.93f, .89f, .82f));
                Shader.SetGlobalColor("_Qub3HemiSky", new Color(.51f, .58f, .74f));
                Shader.SetGlobalColor("_Qub3HemiGround", new Color(.22f, .16f, .28f));
                Shader.SetGlobalColor("_Qub3Ambient", new Color(.18f, .19f, .23f));
                eye.Render();
            }
            finally
            {
                RenderTexture.active = active;
                Shader.SetGlobalVector("_Qub3SunDirection", sun);
                Shader.SetGlobalColor("_Qub3SunColor", colour);
                Shader.SetGlobalColor("_Qub3HemiSky", sky);
                Shader.SetGlobalColor("_Qub3HemiGround", ground);
                Shader.SetGlobalColor("_Qub3Ambient", ambient);
            }
        }

        public void Dispose()
        {
            if (stage) stage.SetActive(false);
            if (eye) eye.targetTexture = null;
            if (target) target.Release();
            OwnedUnityResources.Release(target);
            OwnedUnityResources.Release(stage);
            stage = model = null;
            target = null;
            eye = null;
            key = failed = null;
        }
    }
}
