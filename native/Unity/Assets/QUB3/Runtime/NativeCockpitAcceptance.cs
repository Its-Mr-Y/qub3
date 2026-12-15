#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Read-only graphical acceptance observer. NativeSmoke supplies virtual V and flight/reconnect.
    public sealed class NativeCockpitAcceptance : MonoBehaviour
    {
        double ready = -1;
        bool captured, musicRequested;

        void Update()
        {
            if (captured)
                return;
            var app = GetComponent<NativeApp>();
            if (app.CurrentGame == null || !app.CurrentGame.Playing || !app.View.Cockpit)
                return;
            if (!musicRequested && Environment.GetEnvironmentVariable("QUB3_NATIVE_COCKPIT_MUSIC") == "1")
            {
                musicRequested = true;
                GetComponent<NativeSoundtrack>()?.RequestGesture();
            }
            if (ready < 0)
                ready = Time.realtimeSinceStartupAsDouble;
            if (Time.realtimeSinceStartupAsDouble - ready < 3)
                return;
            captured = true;
            StartCoroutine(CaptureAfterRender(app));
        }

        IEnumerator CaptureAfterRender(NativeApp app)
        {
            yield return new WaitForEndOfFrame();
            var camera = app.View.FlightCamera;
            var cockpit = camera.GetComponent<CockpitView>();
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
            var screenHits = new JObject();
            int visibleRenderedScreens = 0;
            Texture2D frame = null;
            try
            {
                frame = ScreenCapture.CaptureScreenshotAsTexture();
                if (frame)
                {
                    File.WriteAllBytes(Path.Combine(dir, "native-cockpit.png"), frame.EncodeToPNG());
                    if (cockpit && cockpit.Deck)
                    {
                        var framePixels = frame.GetPixels32();
                        int fw = frame.width, fh = frame.height;
                        foreach (string id in CockpitInstruments.ScreenIds)
                        {
                            int cyanHits = 0;
                            var tf = cockpit.Deck.Find("Cockpit " + id);
                            var mf = tf ? tf.GetComponent<MeshFilter>() : null;
                            if (tf && mf && mf.sharedMesh)
                            {
                                Bounds b = mf.sharedMesh.bounds;
                                float minX = fw, maxX = 0, minY = fh, maxY = 0;
                                bool front = true;
                                for (int i = 0; i < 8; i++)
                                {
                                    Vector3 corner = tf.TransformPoint(
                                        b.center + Vector3.Scale(b.extents,
                                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                                    Vector3 sp = camera.WorldToScreenPoint(corner);
                                    if (sp.z <= 0) { front = false; break; }
                                    minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                                    minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
                                }
                                if (front)
                                {
                                    int x0 = Mathf.Clamp(Mathf.FloorToInt(minX), 0, fw - 1);
                                    int x1 = Mathf.Clamp(Mathf.CeilToInt(maxX), 0, fw - 1);
                                    int y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, fh - 1);
                                    int y1 = Mathf.Clamp(Mathf.CeilToInt(maxY), 0, fh - 1);
                                    for (int py = y0; py <= y1; py += 2)
                                        for (int px = x0; px <= x1; px += 2)
                                        {
                                            Color32 c = framePixels[py * fw + px];
                                            if ((c.g >= 145 && c.b >= 130 && c.g >= c.r) || (c.r >= 160 && c.b >= 140))
                                                cyanHits++;
                                        }
                                }
                            }
                            screenHits[id] = cyanHits;
                            if (cyanHits >= 25)
                                visibleRenderedScreens++;
                        }
                    }
                }
            }
            finally
            {
                if (frame) Destroy(frame);
            }
            passed &= visibleRenderedScreens == 5;
            var music = GetComponent<NativeSoundtrack>();
            File.WriteAllText(
                Path.Combine(dir, "native-cockpit.json"),
                new JObject
                {
                    ["passed"] = passed,
                    ["meshes"] = cockpit ? cockpit.MeshCount : 0,
                    ["screens"] = screens,
                    ["renderedScreenHits"] = screenHits,
                    ["renderedScreensVisible"] = visibleRenderedScreens,
                    ["musicReadout"] = music ? music.Readout : "",
                    ["fov"] = camera.fieldOfView,
                    ["aspect"] = camera.aspect,
                    ["physicalInputTested"] = false,
                    ["pixelAlignedBrowserComparison"] = false,
                }.ToString()
            );
            if (!passed)
                Debug.LogError(
                    "Native cockpit acceptance FAIL: missing canopy or live projected screens on rendered frame (" + visibleRenderedScreens + "/5)"
                );
            else
                Debug.Log(
                    "Native cockpit acceptance PASS: actual canopy and five native projected textures visibly rendered (" + visibleRenderedScreens + "/5)"
                );
        }
    }
}
#endif
