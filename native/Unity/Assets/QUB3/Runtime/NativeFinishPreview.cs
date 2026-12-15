using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // An owned, disposable OFFSCREEN voxel paint comparator. Not a flight ship or
    // ShipLiveryView; never alters OriginalArt.Templates, shared materials, or equip.
    // Layer 26 is exclusively reserved here: 27=livery, 28=collection, 29=cockpit.
    // The live camera must exclude all four preview layers.
    public sealed class NativeFinishPreview : MonoBehaviour
    {
        public const int PreviewLayer = 26;
        const float StageHeight = 100000f;
        GameObject stage, subject, retiring;
        Camera eye;
        Light lamp;
        RenderTexture target;
        Qub3.Native.FinishInventoryPresentation.Preview pending;
        string signature;
        int retireFrame = -1;
        int themeRevision = -1;
        public Texture PreviewTexture => pending == null && subject && target ? target : null;
        public bool HasSubject => subject;

        static void Release(UnityEngine.Object o)
        {
            if (!o) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
        static void LayerTree(Transform root)
        {
            root.gameObject.layer = PreviewLayer;
            foreach (Transform child in root) LayerTree(child);
        }

        public void Show(Qub3.Native.FinishInventoryPresentation.Preview next)
        {
            if (next == null) { Hide(); return; }
            // A new accepted profile revision may change hull/other paint or slot.
            string key = next.Id + "/" + next.Slot + "/"
                + next.Loadout.ToString(Newtonsoft.Json.Formatting.None);
            if (key == signature && (subject || pending != null)) return;
            Hide();
            signature = key;
            pending = next;
        }

        public void Hide()
        {
            pending = null; signature = null;
            if (subject)
            {
                subject.SetActive(false);
                retiring = subject;
                retireFrame = Time.frameCount;
                subject = null;
            }
            if (eye) eye.targetTexture = null;
            if (target) { target.Release(); Release(target); target = null; }
            // Stage owns the camera, lamp and exclusively created voxel GameObjects.
            if (stage) Release(stage);
            stage = null; eye = null; lamp = null;
            themeRevision = -1;
        }

        void EnsureStage()
        {
            stage = new GameObject("Finish comparator stage (layer 26)");
            stage.transform.SetParent(transform, false);
            stage.transform.position = Vector3.up * StageHeight;
            stage.layer = PreviewLayer;
            var cameraObject = new GameObject("Finish comparator camera");
            cameraObject.transform.SetParent(stage.transform, false);
            cameraObject.layer = PreviewLayer;
            eye = cameraObject.AddComponent<Camera>();
            eye.enabled = false;
            eye.cullingMask = 1 << PreviewLayer;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = NativeUiTheme.PreviewBg;
            themeRevision = NativeUiTheme.Revision;
            eye.orthographic = true;
            eye.nearClipPlane = .1f;
            eye.farClipPlane = 500f;
            eye.allowHDR = false;
            eye.allowMSAA = false;
            target = new RenderTexture(280, 160, 16, RenderTextureFormat.ARGB32)
            { name = "Finish comparator (owned)", filterMode = FilterMode.Bilinear };
            target.Create();
            eye.targetTexture = target;
            var lightObject = new GameObject("Finish comparator key");
            lightObject.transform.SetParent(stage.transform, false);
            lightObject.layer = PreviewLayer;
            lamp = lightObject.AddComponent<Light>();
            lamp.type = LightType.Directional;
            lamp.cullingMask = 1 << PreviewLayer;
            lamp.shadows = LightShadows.None;
            lamp.color = OriginalArt.ColorOf("#ffeee0");
            lamp.intensity = 1.65f;
            lamp.transform.rotation = Quaternion.LookRotation(new Vector3(.55f, -1f, .8f));
        }

        // OriginalArt.Ship uses a persistent template cache for each paint/loadout.
        // Build ONLY this preview's cells through its existing Voxels API instead;
        // the resulting meshes are exclusively ours and released by OwnedUnityResources.
        static GameObject BuildVoxel(Qub3.Native.FinishInventoryPresentation.Preview choice, Transform parent)
        {
            JObject lo = choice.Loadout;
            var catalog = OriginalArt.Catalog;
            string hull = (string)lo["hull"], weapon = (string)lo["wep"] ?? "laser";
            if (!(catalog["ships"]?[hull]?["vox"] is JArray vox)
                || catalog["weapons"]?[weapon] == null || catalog["hulls"]?[hull] == null)
                return null;
            int paint = (int?)lo["paint"] ?? 0, trim = (int?)lo["trim"] ?? 6,
                engine = (int?)lo["eng"] ?? 0;
            if (!(catalog["paints"] is JArray paints) || paint < 0 || trim < 0
                || paint >= paints.Count || trim >= paints.Count
                || !(catalog["engines"] is JArray engines) || engine < 0 || engine >= engines.Count
                || !(paints[choice.Slot == "paint" ? paint : trim] is JArray targetPaint) || targetPaint.Count < 3
                || (string)paints[choice.Slot == "paint" ? paint : trim][2] != choice.Id)
                return null;
            var pc = OriginalArt.ColorOf((string)paints[paint][1]);
            var dc = OriginalArt.ColorOf((string)paints[trim][1]);
            var team = OriginalArt.ColorOf("#79c6cf");
            var cells = new List<OriginalArt.Cell>(vox.Count);
            foreach (JArray v in vox)
            {
                int x = (int)v[0], y = (int)v[1], z = (int)v[2];
                string shade = (string)v[3];
                Color color = pc;
                switch (shade)
                {
                    case "d": color = dc; break;
                    case "g": case "s": color = team; break;
                    case "e": color = OriginalArt.ColorOf((string)engines[engine][1]); break;
                    case "w": color = OriginalArt.ColorOf((string)catalog["weapons"][weapon]["col"]); break;
                    case "l": color = pc * .68f; break;
                    case "m": color = Color.LerpUnclamped(dc, OriginalArt.ColorOf("#9aa3ad"), .45f); break;
                    case "k": color = Color.LerpUnclamped(dc, OriginalArt.ColorOf("#06080b"), .55f); break;
                }
                int pi = shade == "p" || shade == "l" ? paint
                    : shade == "d" || shade == "m" ? trim : -1;
                var entry = pi < 0 ? null : (JArray)paints[pi];
                string finishId = entry != null && entry.Count > 2 ? (string)entry[2] : null;
                var finish = finishId == null ? null : catalog["finishes"]?[finishId];
                if ((bool?)finish?["patterned"] == true)
                {
                    double vein = Math.Sin(z * .7 + Math.Abs(x) * .85 + y * .28);
                    bool stencil = finishId == "squadStencil";
                    int tier = (int)finish["tier"];
                    string accent = stencil ? "#ffc278"
                        : (string)finish["family"] == "pearlCase" ? "#b8ffed"
                        : tier == 4 ? "#ffb24e" : "#a5d6ff";
                    float blend = stencil ? (vein > .55 ? .85f : 0)
                        : tier == 4 ? (float)Math.Max(0, vein - .62) * 2.3f
                        : (float)((1 + vein) * .09 * (tier - 1));
                    color = Color.LerpUnclamped(color, OriginalArt.ColorOf(accent), blend);
                }
                color *= 1 + ((int)(OriginalArt.Hash(x, y, z) % 7) - 3) * .015f;
                color.a = 1;
                cells.Add(new OriginalArt.Cell { X = x, Y = y, Z = z, Color = color,
                    Glow = "ges".Contains(shade) });
            }
            float voxel = (float)catalog["voxelSize"];
            if (voxel <= 0 || float.IsNaN(voxel) || float.IsInfinity(voxel)) return null;
            var model = OriginalArt.Voxels(hull + " finish preview", cells, voxel,
                Vector3.one * (-voxel / 2), parent);
            model.transform.localScale = Vector3.one * (float)catalog["hulls"][hull]["size"];
            model.AddComponent<OwnedUnityResources>().CaptureMeshes();
            LayerTree(model.transform);
            return model;
        }

        void LateUpdate()
        {
            if (pending == null)
            {
                if (subject && eye && target && themeRevision != NativeUiTheme.Revision)
                {
                    eye.backgroundColor = NativeUiTheme.PreviewBg;
                    themeRevision = NativeUiTheme.Revision;
                    eye.Render();
                }
                return;
            }
            if (Time.frameCount <= retireFrame || retiring) return;
            retiring = null;
            try
            {
                EnsureStage();
                subject = BuildVoxel(pending, stage.transform);
                if (!subject) { Hide(); return; }
                var renderers = subject.GetComponentsInChildren<MeshRenderer>(true);
                if (renderers.Length == 0) { Hide(); return; }
                Bounds bounds = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
                eye.transform.position = bounds.center
                    + new Vector3(.95f, .75f, -1.5f).normalized * Mathf.Max(5, bounds.extents.magnitude * 3);
                eye.transform.LookAt(bounds.center);
                eye.orthographicSize = Mathf.Max(bounds.extents.y,
                    bounds.extents.x / eye.aspect, .5f) * 1.6f;
                eye.Render();
                pending = null;
            }
            catch (Exception error)
            {
                Debug.LogWarning("Finish preview unavailable: " + error.GetType().Name);
                Hide();
            }
        }
        void OnDestroy() => Hide();
    }
}
