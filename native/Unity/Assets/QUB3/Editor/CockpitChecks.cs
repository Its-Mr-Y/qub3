using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class CockpitChecks
    {
        static void Require(bool value, string message)
        {
            if (!value)
                throw new Exception("Original cockpit: " + message);
        }

        static bool Hit(Vector3 direction, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 e1 = b - a,
                e2 = c - a,
                h = Vector3.Cross(direction, e2);
            float determinant = Vector3.Dot(e1, h);
            if (Mathf.Abs(determinant) < 1e-8f)
                return false;
            float inverse = 1 / determinant;
            Vector3 s = -a;
            float u = inverse * Vector3.Dot(s, h);
            if (u < 0 || u > 1)
                return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = inverse * Vector3.Dot(direction, q);
            return v >= 0 && u + v <= 1 && inverse * Vector3.Dot(e2, q) > 0;
        }

        public static void Run()
        {
            var asset = Resources.Load<TextAsset>("OriginalCockpit/cockpit");
            Require(asset, "missing export");
            var model = JObject.Parse(asset.text);
            var source = (JArray)model["meshes"];
            Require(source.Count == 124, "frozen reviewed mesh count");
            var go = new GameObject("Cockpit actual Unity loader check");
            try
            {
                var camera = go.AddComponent<Camera>();
                var view = go.AddComponent<CockpitView>();
                for (int cycle = 0; cycle < 3; cycle++)
                {
                    view.Initialize();
                    Require(
                        view.MeshCount == 124 && view.ScreenMaterials.Count == 5,
                        "incomplete native meshes/screens"
                    );
                    var filters = view.Deck.GetComponentsInChildren<MeshFilter>(true);
                    int triangleCount = 0;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        var mesh = filters[i].sharedMesh;
                        var p = (JArray)source[i]["positions"];
                        var vertices = mesh.vertices;
                        Require(vertices.Length * 3 == p.Count, "vertex count " + i);
                        for (int j = 0; j < vertices.Length; j++)
                            Require(
                                Vector3.Distance(
                                    vertices[j],
                                    new Vector3(
                                        (float)p[3 * j],
                                        (float)p[3 * j + 1],
                                        -(float)p[3 * j + 2]
                                    )
                                ) < 1e-6f,
                                "vertex/reflection " + i
                            );
                        var triangles = mesh.triangles;
                        triangleCount += triangles.Length / 3;
                        var indices = (JArray)source[i]["indices"];
                        for (int j = 0; j < triangles.Length; j += 3)
                            Require(
                                triangles[j] == (int)indices[j]
                                    && triangles[j + 1] == (int)indices[j + 2]
                                    && triangles[j + 2] == (int)indices[j + 1],
                                "winding " + i
                            );
                        var material = filters[i].GetComponent<MeshRenderer>().sharedMaterial;
                        var color = source[i]["material"]["color"];
                        var c = material.GetColor("_Color");
                        Require(
                            Mathf.Abs(c.r - (float)color[0]) < 1e-6f
                                && Mathf.Abs(c.g - (float)color[1]) < 1e-6f
                                && Mathf.Abs(c.b - (float)color[2]) < 1e-6f
                                && Mathf.Abs(c.a - (float)color[3]) < 1e-6f,
                            "source color " + i
                        );
                    }
                    Require(triangleCount == 1417, "frozen reviewed triangles");
                    if (cycle == 0)
                        Coverage(camera, view, filters, (JArray)model["coverage"]);
                    var oldMeshes = filters.Select(f => f.sharedMesh).ToArray();
                    var oldMaterials = filters
                        .Select(f => f.GetComponent<MeshRenderer>().sharedMaterial)
                        .ToArray();
                    view.Release();
                    Require(
                        oldMeshes.All(m => !m) && oldMaterials.All(m => !m),
                        "generated resources survived release"
                    );
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
            var shader = Shader.Find("QUB3/OriginalCockpit");
            Require(shader, "missing shader");
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                Require(
                    message.severity != UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error,
                    message.message
                );
            Debug.Log(
                "Original cockpit PASS: 124 meshes / 1417 triangles, exact loader vertices/winding/colors, 25 source coverage cases, 3 allocation/release cycles"
            );
        }

        static void Coverage(Camera camera, CockpitView view, MeshFilter[] filters, JArray cases)
        {
            var triangles = new List<Vector3>();
            foreach (var f in filters)
            {
                var vertices = f.sharedMesh.vertices;
                foreach (int index in f.sharedMesh.triangles)
                    triangles.Add(vertices[index]);
            }
            foreach (var item in cases)
            {
                camera.fieldOfView = (float)item["fov"];
                camera.aspect = (float)item["aspect"];
                view.Draw(true, camera, false, false);
                float fit = CockpitView.Fit(camera.fieldOfView, camera.aspect);
                Require(Math.Abs(fit - (double)item["fit"]) < 2e-6, "original fit calculation");
                int rays = 0,
                    missed = 0;
                Action<float, float> probe = (x, y) =>
                {
                    rays++;
                    float half = Mathf.Tan(camera.fieldOfView * Mathf.PI / 360);
                    // Inverse fit is equivalent to raycasting actual scaled meshes.
                    var direction = new Vector3(
                        x * half * camera.aspect / fit,
                        y * half / fit,
                        1
                    ).normalized;
                    for (int i = 0; i < triangles.Count; i += 3)
                        if (Hit(direction, triangles[i], triangles[i + 1], triangles[i + 2]))
                            return;
                    missed++;
                };
                const int cols = 48;
                for (int i = 0; i <= cols; i++)
                {
                    float x = -1 + 2f * i / cols;
                    probe(x, .999f);
                    for (int j = 0; j < 6; j++)
                        probe(x, -.999f + j * .08f);
                }
                for (int j = 0; j <= cols / 2; j++)
                {
                    float y = -1 + 4f * j / cols;
                    probe(-.999f, y);
                    probe(.999f, y);
                }
                Require(
                    rays == (int)item["rays"] && missed == (int)item["missed"],
                    "native canopy coverage fov="
                        + camera.fieldOfView
                        + " aspect="
                        + camera.aspect
                        + " misses="
                        + missed
                );
            }
        }
    }
}
