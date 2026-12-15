using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Geometry/materials are exported from the reviewed browser's addLandingGear(), not a substitute design.
    public sealed class LandingGear : MonoBehaviour
    {
        static JObject data;
        public static JObject Data =>
            data
            ?? (data = JObject.Parse(Resources.Load<TextAsset>("OriginalArt/landing-gear").text));
        static readonly Dictionary<int, Material[]> materials = new Dictionary<int, Material[]>();
        public Transform Assembly { get; private set; }
        public float Extension { get; private set; } = .001f;
        float scale;

        public static LandingGear Build(GameObject ship, JObject lo, int stage)
        {
            var result = ship.AddComponent<LandingGear>();
            string hull = (string)lo["hull"];
            var geometry = Data["cases"][hull + "//" + stage];
            int paint = (int?)lo["gearPaint"] ?? -1;
            if (Data["materials"][paint.ToString()] == null)
                paint = -1;
            if (!materials.TryGetValue(paint, out var mats))
            {
                mats = new Material[2];
                for (int i = 0; i < 2; i++)
                {
                    var m = Data["materials"][paint.ToString()][i];
                    var c = m["color"];
                    mats[i] = new Material(OriginalArt.Lit);
                    mats[i].color = new Color((float)c[0], (float)c[1], (float)c[2]);
                    mats[i].SetFloat("_Standard", 1);
                    mats[i].SetFloat("_Metalness", (float)m["metalness"]);
                    mats[i].SetFloat("_Roughness", (float)m["roughness"]);
                }
                materials[paint] = mats;
            }
            result.Assembly = new GameObject("Original landing gear").transform;
            result.Assembly.SetParent(ship.transform, false);
            // Gear is in source hull-local units.
            result.scale =
                (float)OriginalArt.Catalog["hulls"][hull]["size"] / ship.transform.localScale.x;
            int piece = 0;
            foreach (JObject item in (JArray)geometry["pieces"])
            {
                var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                var collider = obj.GetComponent<Collider>();
                if (Application.isPlaying)
                    Destroy(collider);
                else
                    DestroyImmediate(collider);
                obj.name = piece % 2 == 0 ? "Gear strut" : "Gear foot";
                obj.transform.SetParent(result.Assembly, false);
                var p = item["p"];
                var size = item["scale"];
                obj.transform.localPosition = new Vector3((float)p[0], (float)p[1], -(float)p[2]);
                obj.transform.localScale = new Vector3(
                    (float)size[0],
                    (float)size[1],
                    (float)size[2]
                );
                obj.GetComponent<MeshRenderer>().sharedMaterial = mats[piece++ % 2];
            }
            result.Show(false, 0);
            return result;
        }

        public void SnapExtension(float extension)
        {
            Extension = Mathf.Clamp(extension, .001f, 1f);
            Assembly.localScale = new Vector3(scale, scale * Extension, scale);
            Assembly.gameObject.SetActive(Extension > .01f);
        }

        public void Show(bool down, float dt)
        {
            Extension = Mathf.Lerp(Extension, down ? 1 : .001f, 1 - Mathf.Exp(-dt * 5));
            Assembly.localScale = new Vector3(scale, scale * Extension, scale);
            Assembly.gameObject.SetActive(Extension > .01f);
        }
    }
}
