using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class VisualChecks
    {
        public static void Run()
        {
            var report = new JArray();
            foreach (var property in (JObject)OriginalArt.Catalog["hulls"])
            {
                string hull = property.Key;
                var lo = new JObject
                {
                    ["hull"] = hull,
                    ["paint"] = 0,
                    ["trim"] = 6,
                    ["eng"] = 0,
                    ["wep"] = "laser",
                    ["skin"] = "",
                };
                var original = OriginalArt.Spawn(hull, null);
                var native = OriginalArt.Ship(lo, 0, null);
                var expected = Geometry(original);
                var actual = Geometry(native);
                if (expected.Count != actual.Count)
                    throw new Exception(
                        hull
                            + " exposed vertex count differs: "
                            + actual.Count
                            + " vs "
                            + expected.Count
                    );
                double max = 0;
                for (int i = 0; i < expected.Count; i++)
                    max = Math.Max(max, Vector3.Distance(expected[i], actual[i]));
                if (max > 1e-4)
                    throw new Exception(hull + " original vertex mismatch " + max);
                report.Add(
                    new JObject
                    {
                        ["hull"] = hull,
                        ["vertices"] = actual.Count,
                        ["maxPositionDifferenceMeters"] = max,
                    }
                );
                UnityEngine.Object.DestroyImmediate(original);
                UnityEngine.Object.DestroyImmediate(native);
            }
            int gearCases = 0;
            foreach (var entry in (JObject)LandingGear.Data["cases"])
            {
                var parts = entry.Key.Split('/');
                var obj = new GameObject("Gear check");
                float hullScale = (float)OriginalArt.Catalog["hulls"][parts[0]]["size"];
                obj.transform.localScale =
                    Vector3.one
                    * (
                        parts[1] == ""
                            ? hullScale
                            : (float)OriginalArt.Catalog["hulls"][parts[0]]["r"] * hullScale / 3.8f
                    );
                var lo = new JObject { ["hull"] = parts[0], ["skin"] = parts[1] };
                var gear = LandingGear.Build(obj, lo, int.Parse(parts[2]));
                if (gear.Assembly.gameObject.activeSelf)
                    throw new Exception("retracted gear visible");
                gear.Show(true, 10);
                if (!gear.Assembly.gameObject.activeSelf || gear.Assembly.childCount != 6)
                    throw new Exception("deployed gear missing");
                for (int i = 0; i < 6; i++)
                {
                    var expectedPiece = entry.Value["pieces"][i];
                    var p = expectedPiece["p"];
                    var size = expectedPiece["scale"];
                    var actualPiece = gear.Assembly.GetChild(i);
                    var expectedPosition =
                        new Vector3((float)p[0], (float)p[1], -(float)p[2]) * hullScale;
                    var expectedSize =
                        new Vector3((float)size[0], (float)size[1], (float)size[2]) * hullScale;
                    if (
                        Vector3.Distance(actualPiece.position, expectedPosition) > 1e-5f
                        || Vector3.Distance(actualPiece.lossyScale, expectedSize) > 1e-5f
                    )
                        throw new Exception("original gear transform mismatch " + entry.Key);
                    if (actualPiece.GetComponent<Collider>())
                        throw new Exception("presentation gear cannot own physics");
                }
                UnityEngine.Object.DestroyImmediate(obj);
                gearCases++;
            }
            Debug.Log("PASS source landing gear transforms: " + gearCases + " cases");
            var reference = JObject.Parse(
                File.ReadAllText("Assets/QUB3/Editor/VisualReference.json")
            );
            double maxPosition = 0,
                maxColor = 0;
            foreach (JObject item in (JArray)reference["cases"])
            {
                var obj = OriginalArt.Ship((JObject)item["lo"], (int)item["stage"], null);
                var geometry = Geometry(obj);
                var colors = Colors(obj);
                if (geometry.Count != (int)item["vertices"])
                    throw new Exception("Source exposed triangle count differs " + item["lo"]);
                foreach (JObject sample in (JArray)item["samples"])
                {
                    int i = (int)sample["index"];
                    var pos = (JArray)sample["p"];
                    var c = (JArray)sample["c"];
                    maxPosition = Math.Max(
                        maxPosition,
                        Vector3.Distance(
                            geometry[i],
                            new Vector3((float)pos[0], (float)pos[1], (float)pos[2])
                        )
                    );
                    maxColor = Math.Max(
                        maxColor,
                        Math.Max(
                            Math.Abs(colors[i].r - (double)c[0]),
                            Math.Max(
                                Math.Abs(colors[i].g - (double)c[1]),
                                Math.Abs(colors[i].b - (double)c[2])
                            )
                        )
                    );
                }
                UnityEngine.Object.DestroyImmediate(obj);
            }
            if (maxPosition > 1e-4 || maxColor > 1e-5)
                throw new Exception(
                    "Original source mesh/color samples differ " + maxPosition + " / " + maxColor
                );
            var test = new GameObject("Origin precision acceptance");
            var view = test.AddComponent<WorldView>();
            view.OriginX = 1e9;
            view.OriginY = -1e9;
            view.OriginZ = 1e9;
            var wire = new Qub3.Native.V3(1e9 + .0123, -1e9 + .0456, 1e9 + .0789);
            var relative = view.Relative(wire);
            if (
                Math.Abs(relative.x - .0123) > 1e-7
                || Math.Abs(relative.y - .0456) > 1e-7
                || Math.Abs(relative.z + .0789) > 1e-7
            )
                throw new Exception(
                    "Floating origin loses centimeter-scale presentation precision"
                );
            UnityEngine.Object.DestroyImmediate(test);
            Directory.CreateDirectory("Builds");
            File.WriteAllText(
                "Builds/original-art-parity.json",
                new JObject
                {
                    ["unity"] = Application.unityVersion,
                    ["passed"] = true,
                    ["checks"] = report,
                    ["farOriginCentimeterCheck"] = true,
                    ["sourceLandingGearCases"] = gearCases,
                    ["sourceSampleCases"] = ((JArray)reference["cases"]).Count,
                    ["sourceMaxPositionDifferenceMeters"] = maxPosition,
                    ["sourceMaxColorChannelDifference"] = maxColor,
                }.ToString()
            );
            Debug.Log("PASS original browser vs native voxel geometry: " + report.Count + " hulls");
        }

        static List<Color> Colors(GameObject root)
        {
            var list = new List<Color>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var colors = filter.sharedMesh.colors;
                foreach (int index in filter.sharedMesh.triangles)
                    list.Add(colors[index]);
            }
            return list;
        }

        static List<Vector3> Geometry(GameObject root)
        {
            var list = new List<Vector3>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var transform = filter.transform.localToWorldMatrix;
                var vertices = filter.sharedMesh.vertices;
                foreach (int index in filter.sharedMesh.triangles)
                    list.Add(transform.MultiplyPoint3x4(vertices[index]));
            }
            return list;
        }
    }
}
