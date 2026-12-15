using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Station fish thumbnails (browser fishSprite): each original creature is rendered once per size,
    // in the browser's three-quarter orthographic view, into a small cached texture. Layer 30 is private
    // to this renderer; CreatureCollectionPreview owns 28.
    public sealed class NativeFishIcons : MonoBehaviour
    {
        const int IconLayer = 30;
        const float StageHeight = 103000f;
        static NativeFishIcons instance;

        readonly Dictionary<(string, int, bool), Texture2D> icons = new Dictionary<(string, int, bool), Texture2D>();
        readonly Queue<(string, int, bool)> queue = new Queue<(string, int, bool)>();
        GameObject stage;
        Camera eye;
        Light key;

        public static bool Has(string species) =>
            species != null && CreatureArt.Catalog["models"]?[species] != null;

        // Call during OnGUI. Draws nothing on the first frames while the icon is queued.
        public static void Draw(Rect rect, string species, bool silhouette = false)
        {
            if (Event.current.type != EventType.Repaint || !Has(species))
                return;
            if (!instance)
            {
                var host = new GameObject("Station fish icons");
                instance = host.AddComponent<NativeFishIcons>();
            }
            var id = (species, Mathf.RoundToInt(rect.width), silhouette);
            if (instance.icons.TryGetValue(id, out var icon))
            {
                if (icon)
                    GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
                return;
            }
            instance.icons.Add(id, null); // queued once; a failed render stays blank instead of retrying
            instance.queue.Enqueue(id);
        }

        // One icon per frame, outside OnGUI.
        void LateUpdate()
        {
            if (queue.Count > 0)
                Render(queue.Dequeue());
        }

        void EnsureStage()
        {
            if (stage)
                return;
            stage = new GameObject("Fish icon offscreen stage (layer 30)");
            stage.transform.SetParent(transform, false);
            stage.transform.position = Vector3.up * StageHeight;
            var cameraObject = new GameObject("Fish icon camera");
            cameraObject.transform.SetParent(stage.transform, false);
            eye = cameraObject.AddComponent<Camera>();
            eye.enabled = false; // renders only on request
            eye.cullingMask = 1 << IconLayer;
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = Color.clear;
            eye.orthographic = true;
            eye.nearClipPlane = .1f;
            eye.farClipPlane = 500f;
            eye.allowHDR = false;
            eye.allowMSAA = false;
            var lamp = new GameObject("Fish icon key");
            lamp.transform.SetParent(stage.transform, false);
            key = lamp.AddComponent<Light>();
            key.type = LightType.Directional;
            key.cullingMask = 1 << IconLayer;
            key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.LookRotation(new Vector3(.6f, -1f, .8f));
            key.enabled = false;
        }

        static void LayerTree(Transform node)
        {
            node.gameObject.layer = IconLayer;
            foreach (Transform child in node)
                LayerTree(child);
        }

        void Render((string species, int px, bool silhouette) id)
        {
            var definition = (JObject)CreatureArt.Catalog["models"][id.species];
            EnsureStage();
            GameObject subject = null;
            RenderTexture target = null;
            var previous = RenderTexture.active;
            try
            {
                subject = CreatureArt.Spawn(id.species, stage.transform, id.silhouette);
                LayerTree(subject.transform);
                float factor = CreatureArt.DisplayScale(id.species);
                subject.transform.localScale = Vector3.one * factor;
                Frame(definition, factor);
                var sector = (string)definition["sector"];
                ColorUtility.TryParseHtmlString(
                    sector == "haven" ? "#ffe0b8" : sector == "drift" ? "#e8efe0" : "#b3aed6", out var color);
                key.color = color;
                key.intensity = sector == "rim" ? 1.2f : 2.2f;
                key.enabled = !id.silhouette;
                foreach (var billboard in subject.GetComponentsInChildren<CreatureArtBillboard>(true))
                {
                    billboard.enabled = false;
                    billboard.transform.rotation = eye.transform.rotation;
                }
                int size = Mathf.Clamp(id.px * 2, 16, 256);
                target = RenderTexture.GetTemporary(size, size, 16, RenderTextureFormat.ARGB32);
                eye.targetTexture = target;
                eye.Render();
                RenderTexture.active = target;
                var icon = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Fish icon " + id.species,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                icon.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                icon.Apply(false, true);
                icons[(id.species, id.px, id.silhouette)] = icon;
            }
            catch (System.Exception error)
            {
                Debug.LogWarning("Fish icon unavailable: " + error.Message);
            }
            finally
            {
                RenderTexture.active = previous;
                eye.targetTexture = null;
                key.enabled = false;
                if (target)
                    RenderTexture.ReleaseTemporary(target);
                // Immediate: releases the creature template lease before the next icon spawns.
                if (subject)
                    DestroyImmediate(subject);
            }
        }

        // Browser frameArtCamera: eight source min/max corners, centred, 15% padding.
        void Frame(JObject definition, float factor)
        {
            var d = (JArray)definition["direction"];
            var dir = new Vector3((float)d[0], (float)d[1], -(float)d[2]).normalized;
            eye.transform.localPosition = dir * 100f;
            eye.transform.LookAt(stage.transform.position);
            var low = (JArray)definition["min"];
            var high = (JArray)definition["max"];
            Vector2 min = Vector2.one * float.MaxValue, max = Vector2.one * float.MinValue;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                var local = new Vector3((float)(x == 0 ? low[0] : high[0]), (float)(y == 0 ? low[1] : high[1]),
                    -(float)(z == 0 ? low[2] : high[2])) * factor;
                Vector2 point = eye.transform.InverseTransformPoint(stage.transform.TransformPoint(local));
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            eye.transform.position += eye.transform.right * ((min.x + max.x) * .5f)
                + eye.transform.up * ((min.y + max.y) * .5f);
            eye.orthographicSize = Mathf.Max(max.x - min.x, max.y - min.y) * .5f * 1.15f;
        }

        void OnDestroy()
        {
            foreach (var icon in icons.Values)
                if (icon)
                    Destroy(icon);
            icons.Clear();
            if (instance == this)
                instance = null;
        }
    }
}
