#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Read-only graphical acceptance observer. NativeSmoke supplies virtual V and flight/reconnect.
    public sealed class NativeCockpitAcceptance : MonoBehaviour
    {
        double ready = -1;
        bool captured;

        void Update()
        {
            if (captured)
                return;
            var app = GetComponent<NativeApp>();
            if (app.CurrentGame == null || !app.CurrentGame.Playing || !app.View.Cockpit)
                return;
            if (ready < 0)
                ready = Time.realtimeSinceStartupAsDouble;
            if (Time.realtimeSinceStartupAsDouble - ready < 3)
                return;
            captured = true;
            var cockpit = app.View.FlightCamera.GetComponent<CockpitView>();
            string dir =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_CAPTURE_DIR")
                ?? Path.Combine(Application.persistentDataPath, "acceptance");
            Directory.CreateDirectory(dir);
            var screens = new JArray();
            bool passed =
                cockpit && cockpit.MeshCount == 124 && cockpit.Deck.gameObject.activeInHierarchy;
            if (cockpit)
            {
                foreach (var pair in cockpit.ScreenMaterials)
                {
                    Texture texture = pair.Value.mainTexture;
                    bool bound = texture && texture != Texture2D.blackTexture;
                    int bright = 0;
                    if (bound)
                    {
                        // Blit handles unreadable native texture/RT consistently and never mutates the live instrument.
                        var previous = RenderTexture.active;
                        var copy = RenderTexture.GetTemporary(
                            texture.width,
                            texture.height,
                            0,
                            RenderTextureFormat.ARGB32
                        );
                        var pixels = new Texture2D(
                            texture.width,
                            texture.height,
                            TextureFormat.RGBA32,
                            false
                        );
                        try
                        {
                            Graphics.Blit(texture, copy);
                            RenderTexture.active = copy;
                            pixels.ReadPixels(new Rect(0, 0, copy.width, copy.height), 0, 0);
                            pixels.Apply();
                            foreach (var pixel in pixels.GetPixels32())
                                if (Math.Max(pixel.r, Math.Max(pixel.g, pixel.b)) > 110)
                                    bright++;
                            File.WriteAllBytes(
                                Path.Combine(dir, "cockpit-screen-" + pair.Key + ".png"),
                                pixels.EncodeToPNG()
                            );
                        }
                        finally
                        {
                            RenderTexture.active = previous;
                            RenderTexture.ReleaseTemporary(copy);
                            Destroy(pixels);
                        }
                    }
                    passed &= bound && bright > 50;
                    screens.Add(
                        new JObject
                        {
                            ["id"] = pair.Key,
                            ["bound"] = bound,
                            ["width"] = texture ? texture.width : 0,
                            ["height"] = texture ? texture.height : 0,
                            ["brightPixels"] = bright,
                        }
                    );
                }
            }
            passed &= screens.Count == 5;
            File.WriteAllText(
                Path.Combine(dir, "native-cockpit.json"),
                new JObject
                {
                    ["passed"] = passed,
                    ["meshes"] = cockpit ? cockpit.MeshCount : 0,
                    ["screens"] = screens,
                    ["fov"] = app.View.FlightCamera.fieldOfView,
                    ["aspect"] = app.View.FlightCamera.aspect,
                    ["physicalInputTested"] = false,
                    ["pixelAlignedBrowserComparison"] = false,
                }.ToString()
            );
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, "native-cockpit.png"));
            if (!passed)
                Debug.LogError(
                    "Native cockpit acceptance FAIL: missing canopy or live projected screens"
                );
            else
                Debug.Log(
                    "Native cockpit acceptance PASS: actual canopy and five native projected textures"
                );
        }
    }
}
#endif
