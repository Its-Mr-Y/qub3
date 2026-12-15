using System;
using System.Linq;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class ProjectionChecks
    {
        public static void Run()
        {
            var root = new GameObject("Native instrument font bounds check");
            try
            {
                var instruments = root.AddComponent<CockpitInstruments>();
                instruments.Initialize(null);
                instruments.SetVisible(true);
                var labels = root.GetComponentsInChildren<TextMesh>(true);
                foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                    camera.Render();
                foreach (var label in labels)
                {
                    var bounds = label.GetComponent<MeshRenderer>().bounds;
                    Debug.Log(
                        "PROJECTION FONT "
                            + label.text
                            + " worldBounds="
                            + bounds.size
                            + " characterSize="
                            + label.characterSize
                    );
                    if (bounds.size.y < 10 || bounds.size.y > 40)
                        throw new Exception(
                            "Projection font not in original 26px title range: " + bounds.size.y
                        );
                }
                if (instruments.Screens.Length != 5 || labels.Length != 5)
                    throw new Exception("Missing original screen titles/textures");
                Debug.Log("Native projection glyph bounds PASS");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
