using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Journey's disposable, offscreen view of the server-confirmed fish log. No service requests.
    // Layer 28 is reserved exclusively for this view; layer 29 is cockpit instrumentation.
    public sealed class CreatureCollectionPreview : MonoBehaviour
    {
        public const int PreviewLayer = 28;
        const int Resolution = 256;
        const float StageHeight = 100000f;

        GameObject stage;
        GameObject subject;
        GameObject retiring;
        int retireFrame = -1;
        Camera eye;
        Light key;
        RenderTexture target;
        string selectedId;
        bool silhouette;
        bool dirty;
        float orbit;
        int themeRevision = -1;

        // Read-only observer for an eventual native Journey smoke. These do NOT certify GPU pixels.
        public string SelectedId => selectedId;
        public bool IsSilhouette => selectedId != null && silhouette;
        public bool HasSubject => subject != null;
        public Texture PreviewTexture => selectedId == null ? null : target;

        static void Release(UnityEngine.Object o)
        {
            if (!o)
                return;
            if (Application.isPlaying)
                Destroy(o);
            else
                DestroyImmediate(o);
        }

        static void LayerTree(Transform node)
        {
            node.gameObject.layer = PreviewLayer;
            foreach (Transform child in node)
                LayerTree(child);
        }

        void EnsureStage()
        {
            if (stage)
                return;
            stage = new GameObject("Journey creature offscreen stage (layer 28)");
            stage.layer = PreviewLayer;
            stage.transform.SetParent(transform, false);
            stage.transform.position = Vector3.up * StageHeight;
            var cameraObject = new GameObject("Journey collection camera");
            cameraObject.layer = PreviewLayer;
            cameraObject.transform.SetParent(stage.transform, false);
            eye = cameraObject.AddComponent<Camera>();
            eye.enabled = false; // Render only after a selection/orbit change; never draw to flight view.
            eye.cullingMask = 1 << PreviewLayer;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = NativeUiTheme.PreviewBg;
            themeRevision = NativeUiTheme.Revision;
            eye.orthographic = true;
            eye.nearClipPlane = .1f;
            eye.farClipPlane = 500f;
            eye.allowHDR = false;
            eye.allowMSAA = false;
            target = new RenderTexture(Resolution, Resolution, 16, RenderTextureFormat.ARGB32)
            {
                name = "Journey original creature (owned)",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            target.Create();
            eye.targetTexture = target;
            var lamp = new GameObject("Journey collection sector key");
            lamp.layer = PreviewLayer;
            lamp.transform.SetParent(stage.transform, false);
            key = lamp.AddComponent<Light>();
            key.type = LightType.Directional;
            key.cullingMask = 1 << PreviewLayer;
            key.shadows = LightShadows.None;
            // Source key.position = (-.6, 1, .8); Unity reflects Z.
            key.transform.rotation = Quaternion.LookRotation(new Vector3(.6f, -1f, .8f));
        }

        // Call ONLY with a FISH_KEYS entry and server profile.flog count. The caller retains authority.
        public void Show(string species, bool discovered)
        {
            if (CreatureArt.Catalog["models"]?[species] == null)
                throw new ArgumentException("Unknown collection species", nameof(species));
            bool nextSilhouette = !discovered;
            if (selectedId == species && silhouette == nextSilhouette)
                return;
            Retire(); // Never have two collection art instances live at once.
            selectedId = species;
            silhouette = nextSilhouette;
            orbit = 0;
            dirty = true;
        }

        public void Rotate(float degrees)
        {
            if (selectedId == null)
                return;
            orbit = (orbit + degrees) % 360f;
            dirty = true;
        }

        void Retire()
        {
            if (!subject)
                return;
            subject.SetActive(false);
            retiring = subject;
            retireFrame = Time.frameCount;
            subject = null;
            // Destroy is deferred in play mode: wait for CreatureArtInstance.OnDestroy to
            // release its lease BEFORE Spawn/eviction. Never ClearInactive here.
            Release(retiring);
        }

        public void Hide()
        {
            selectedId = null;
            dirty = false;
            Retire();
            if (eye)
                eye.targetTexture = null;
            if (target)
            {
                target.Release();
                Release(target);
                target = null;
            }
            // The stage survives a tab switch; recreated target is bound on next Show.
        }

        void Frame(JObject definition)
        {
            var direction = (JArray)definition["direction"];
            var dir = new Vector3(
                (float)direction[0],
                (float)direction[1],
                -(float)direction[2]
            ).normalized;
            dir = Quaternion.AngleAxis(orbit, Vector3.up) * dir;
            eye.transform.localPosition = dir * 100f;
            eye.transform.LookAt(stage.transform.position);
            // Match frameArtCamera: project eight source min/max corners, centre the resulting
            // image and add 15% padding. Scale cancels between the corners and display size.
            var low = (JArray)definition["min"];
            var high = (JArray)definition["max"];
            float factor = CreatureArt.DisplayScale(selectedId);
            float minX = float.MaxValue,
                maxX = float.MinValue;
            float minY = float.MaxValue,
                maxY = float.MinValue;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                var local =
                    new Vector3(
                        (float)(x == 0 ? low[0] : high[0]),
                        (float)(y == 0 ? low[1] : high[1]),
                        -(float)(z == 0 ? low[2] : high[2])
                    ) * factor;
                var point = eye.transform.InverseTransformPoint(
                    stage.transform.TransformPoint(local)
                );
                minX = Mathf.Min(minX, point.x);
                maxX = Mathf.Max(maxX, point.x);
                minY = Mathf.Min(minY, point.y);
                maxY = Mathf.Max(maxY, point.y);
            }
            eye.transform.position +=
                eye.transform.right * ((minX + maxX) * .5f)
                + eye.transform.up * ((minY + maxY) * .5f);
            eye.orthographicSize =
                Mathf.Max((maxY - minY) * .5f, (maxX - minX) * .5f / eye.aspect) * 1.15f;
        }

        void LateUpdate()
        {
            if (selectedId == null)
                return;
            if (!dirty)
            {
                if (subject && eye && target && themeRevision != NativeUiTheme.Revision)
                {
                    eye.backgroundColor = NativeUiTheme.PreviewBg;
                    themeRevision = NativeUiTheme.Revision;
                    eye.Render();
                }
                return;
            }
            // Unity's deferred Destroy has not necessarily run yet in this frame.
            if (Time.frameCount <= retireFrame || retiring)
                return;
            retiring = null;
            EnsureStage();
            if (!target)
            {
                target = new RenderTexture(Resolution, Resolution, 16, RenderTextureFormat.ARGB32)
                {
                    name = "Journey original creature (owned)",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                };
                target.Create();
                eye.targetTexture = target;
            }
            if (!subject)
            {
                subject = CreatureArt.Spawn(selectedId, stage.transform, silhouette);
                LayerTree(subject.transform); // Includes glow sprites and every shade mesh.
                subject.transform.localScale = Vector3.one * CreatureArt.DisplayScale(selectedId);
            }
            var def = (JObject)CreatureArt.Catalog["models"][selectedId];
            Frame(def);
            var sector = (string)def["sector"];
            // Browser hemisphere and two directional sources cannot be exactly reproduced by
            // the current single-pass CreatureLit shader. Match the browser's KEY hue/strength.
            ColorUtility.TryParseHtmlString(
                sector == "haven" ? "#ffe0b8"
                    : sector == "drift" ? "#e8efe0"
                    : "#b3aed6",
                out var color
            );
            key.color = color;
            key.intensity = sector == "rim" ? 1.2f : 2.2f;
            key.enabled = !silhouette;
            // CreatureArtBillboard normally uses Camera.main (flight); this view must use its
            // own eye, without changing the library's gallery/world billboard semantics.
            foreach (var billboard in subject.GetComponentsInChildren<CreatureArtBillboard>(true))
            {
                billboard.enabled = false;
                billboard.transform.rotation = eye.transform.rotation;
            }
            if (themeRevision != NativeUiTheme.Revision)
            {
                eye.backgroundColor = NativeUiTheme.PreviewBg;
                themeRevision = NativeUiTheme.Revision;
            }
            eye.Render();
            dirty = false;
        }

        void OnDestroy()
        {
            Hide();
            // Destruction of stage's child art instance releases its template lease through
            // CreatureArtInstance.OnDestroy; never evict cache while that callback is pending.
            Release(stage);
        }
    }
}
