#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Qub3.UnityClient
{
    // Opt-in offline art inspector. Invoke a development build with --creature-gallery; NO sign-in/server/gameplay.
    // The accompanying NativeApp.Boot patch must skip its bootstrap for this command-line flag.
    public sealed class CreatureArtGallery : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--creature-gallery") < 0)
                return;
            var root = new GameObject("Offline original-creature gallery");
            DontDestroyOnLoad(root);
            root.AddComponent<CreatureArtGallery>();
        }

        Camera cam;
        GameObject subject;
        int index;
        float orbit;
        float zoom = 1;
        bool silhouette;

        void Start()
        {
            var eye = new GameObject("Gallery orthographic camera");
            eye.transform.SetParent(transform, false);
            cam = eye.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.035f, .045f, .072f);
            var key = new GameObject("Gallery key");
            key.transform.SetParent(transform, false);
            var light = key.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Color.white;
            light.intensity = 2.2f;
            key.transform.rotation = Quaternion.Euler(48, 145, 0);
            RenderCurrent();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--creature-gallery-smoke") >= 0)
                StartCoroutine(Smoke());
        }

        void RenderCurrent()
        {
            if (subject)
                Destroy(subject);
            // Destroy is deferred: only one new model per frame; no more than two pinned templates at once.
            string id = (string)CreatureArt.Order[index];
            subject = CreatureArt.Spawn(id, transform, silhouette);
            subject.transform.localScale = Vector3.one * CreatureArt.DisplayScale(id);
            Frame();
        }

        void Frame()
        {
            if (!cam || !subject)
                return;
            var d = CreatureArt.Catalog["models"][(string)CreatureArt.Order[index]];
            var dir = d["direction"];
            var look = new Vector3((float)dir[0], (float)dir[1], -(float)dir[2]).normalized;
            look = Quaternion.AngleAxis(orbit, Vector3.up) * look;
            cam.transform.position = look * 100;
            cam.transform.LookAt(Vector3.zero);
            var low = d["min"];
            var high = d["max"];
            float scale = CreatureArt.DisplayScale((string)CreatureArt.Order[index]);
            float minX = float.MaxValue,
                maxX = float.MinValue,
                minY = float.MaxValue,
                maxY = float.MinValue;
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                var point =
                    new Vector3(
                        (float)(x == 0 ? low[0] : high[0]),
                        (float)(y == 0 ? low[1] : high[1]),
                        -(float)(z == 0 ? low[2] : high[2])
                    ) * scale;
                var projected = cam.transform.InverseTransformPoint(point);
                minX = Mathf.Min(minX, projected.x);
                maxX = Mathf.Max(maxX, projected.x);
                minY = Mathf.Min(minY, projected.y);
                maxY = Mathf.Max(maxY, projected.y);
            }
            cam.transform.position +=
                cam.transform.right * (minX + maxX) * .5f + cam.transform.up * (minY + maxY) * .5f;
            float aspect = Mathf.Max(.1f, cam.aspect);
            cam.orthographicSize =
                Mathf.Max((maxY - minY) * .5f, (maxX - minX) * .5f / aspect) * 1.15f * zoom;
        }

        void Update()
        {
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.rightArrowKey.wasPressedThisFrame || k.pageDownKey.wasPressedThisFrame)
                {
                    index = (index + 1) % CreatureArt.Order.Count;
                    RenderCurrent();
                }
                if (k.leftArrowKey.wasPressedThisFrame || k.pageUpKey.wasPressedThisFrame)
                {
                    index = (index + CreatureArt.Order.Count - 1) % CreatureArt.Order.Count;
                    RenderCurrent();
                }
                if (k.tKey.wasPressedThisFrame)
                {
                    silhouette = !silhouette;
                    RenderCurrent();
                }
                if (k.aKey.isPressed)
                    orbit -= 55 * Time.unscaledDeltaTime;
                if (k.dKey.isPressed)
                    orbit += 55 * Time.unscaledDeltaTime;
            }
            var mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.leftButton.isPressed)
                    orbit += mouse.delta.ReadValue().x * .3f;
                zoom = Mathf.Clamp(zoom - mouse.scroll.ReadValue().y * .001f, .55f, 3f);
            }
            Frame();
        }

        void OnGUI()
        {
            string id = (string)CreatureArt.Order[index];
            var d = CreatureArt.Catalog["models"][id];
            GUILayout.BeginArea(new Rect(15, 15, 550, 120), GUI.skin.box);
            GUILayout.Label(
                (index + 1)
                    + " / "
                    + CreatureArt.Order.Count
                    + " · "
                    + d["name"]
                    + " · "
                    + d["sector"]
                    + " · "
                    + d["rarity"]
            );
            GUILayout.Label(
                id
                    + " · original voxel triangles "
                    + d["triangles"]
                    + " · source preview size "
                    + d["size"]
            );
            GUILayout.Label(
                "←/→ or PgUp/PgDn: all models · drag / A,D: orbit · wheel: zoom · T: silhouette"
            );
            GUILayout.Label("OFFLINE ART ONLY · No catch, rope, phase, progress or server session");
            GUILayout.EndArea();
        }

        IEnumerator Smoke()
        {
            string dir =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
                ?? Path.Combine(Application.persistentDataPath, "acceptance");
            Directory.CreateDirectory(dir);
            var cases = new JArray();
            int errors = 0;
            Application.LogCallback logger = (message, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    errors++;
            };
            Application.logMessageReceived += logger;
            bool passed = true;
            for (index = 0; index < CreatureArt.Order.Count; index++)
            {
                RenderCurrent();
                yield return null;
                yield return new WaitForEndOfFrame();
                var image = ScreenCapture.CaptureScreenshotAsTexture();
                int visible = 0;
                try
                {
                    // Center crop excludes the gallery title/UI: require actual nonbackground model pixels.
                    var pixels = image.GetPixels32();
                    for (int y = image.height / 5; y < image.height * 4 / 5; y++)
                    for (int x = image.width / 5; x < image.width * 4 / 5; x++)
                    {
                        var p = pixels[y * image.width + x];
                        if (Math.Abs(p.r - 9) + Math.Abs(p.g - 11) + Math.Abs(p.b - 18) > 40)
                            visible++;
                    }
                    string id = (string)CreatureArt.Order[index];
                    File.WriteAllBytes(
                        Path.Combine(dir, "creature-" + id + ".png"),
                        image.EncodeToPNG()
                    );
                    bool ok =
                        visible > 100
                        && CreatureArt.CachedCount <= CreatureArt.MaxTemplates
                        && CreatureArt.ActiveCount == 1;
                    passed &= ok;
                    cases.Add(
                        new JObject
                        {
                            ["id"] = id,
                            ["passed"] = ok,
                            ["modelPixels"] = visible,
                            ["cachedTemplates"] = CreatureArt.CachedCount,
                            ["activeInstances"] = CreatureArt.ActiveCount,
                        }
                    );
                }
                finally
                {
                    Destroy(image);
                }
            }
            // Do not leave index past catalogue end for OnGUI/Update during final teardown.
            index = 0;
            Destroy(subject);
            subject = null;
            yield return null;
            CreatureArt.ClearInactive();
            passed &= errors == 0 && CreatureArt.ActiveCount == 0 && CreatureArt.CachedCount == 0;
            Application.logMessageReceived -= logger;
            File.WriteAllText(
                Path.Combine(dir, "creature-gallery.json"),
                new JObject
                {
                    ["passed"] = passed,
                    ["renderingErrors"] = errors,
                    ["cases"] = cases,
                    ["activeAfterCleanup"] = CreatureArt.ActiveCount,
                    ["cachedAfterCleanup"] = CreatureArt.CachedCount,
                    ["fishingGameplayTested"] = false,
                    ["pixelAlignedBrowserComparison"] = false,
                }.ToString()
            );
            Debug.Log(
                "Native original-creature gallery "
                    + (passed ? "PASS" : "FAIL")
                    + ": 45 actual rendered models and cache teardown"
            );
            Application.Quit(passed ? 0 : 1);
        }

        void OnDestroy()
        {
            // Shared template resources are never destroyed while their instances remain alive.
            if (subject)
                Destroy(subject);
        }
    }
}
#endif
