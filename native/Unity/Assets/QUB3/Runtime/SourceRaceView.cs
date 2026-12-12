using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Original source time-trial hoops: [r, tube, 8, 56]. Presentation only.
    public sealed class SourceRaceView : IDisposable
    {
        readonly List<Transform> rings = new List<Transform>();
        readonly List<Material> materials = new List<Material>();
        readonly SourceRace.Course course;
        readonly Mesh meshLarge, meshSmall;
        static readonly Color StartColor = Hex("#ffd25a"), CurrentColor = Hex("#5ff7e6"), DimColor = Hex("#3a5c6a");
        static Color Hex(string value) { ColorUtility.TryParseHtmlString(value, out var color); return color; }
        static Mesh Torus(float radius, float tube)
        {
            const int radial = 8, tubular = 56;
            var vertices = new Vector3[(radial + 1) * (tubular + 1)];
            var indices = new int[radial * tubular * 6];
            for (int i = 0; i <= tubular; ++i)
                for (int j = 0; j <= radial; ++j)
                {
                    float u = i * 2f * Mathf.PI / tubular, v = j * 2f * Mathf.PI / radial;
                    vertices[i * (radial + 1) + j] = new Vector3(
                        (radius + tube * Mathf.Cos(v)) * Mathf.Cos(u),
                        (radius + tube * Mathf.Cos(v)) * Mathf.Sin(u),
                        tube * Mathf.Sin(v));
                }
            int k = 0;
            for (int i = 0; i < tubular; ++i)
                for (int j = 0; j < radial; ++j)
                {
                    int a = i * (radial + 1) + j, b = (i + 1) * (radial + 1) + j;
                    indices[k++] = a; indices[k++] = b; indices[k++] = a + 1;
                    indices[k++] = b; indices[k++] = b + 1; indices[k++] = a + 1;
                }
            var mesh = new Mesh { name = "Original race ring" };
            mesh.vertices = vertices;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
        public SourceRaceView(SourceRace.Course course, Transform parent, Func<V3, Vector3> relative)
        {
            this.course = course;
            if (course == null) return;
            meshLarge = Torus(1, 1.4f / (float)course.Gates[0].Radius);
            meshSmall = Torus(1, 1.1f / (float)course.Gates[0].Radius);
            try
            {
                for (int i = 0; i < course.Gates.Length; ++i)
                {
                    var gate = course.Gates[i];
                    var go = new GameObject("Source time-trial gate " + i);
                    go.transform.SetParent(parent, false);
                    go.transform.position = relative(gate.Center);
                    go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, WorldView.Position(gate.Normal));
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = gate.Radius > 20 ? meshLarge : meshSmall;
                    var renderer = go.AddComponent<MeshRenderer>();
                    var shader = Shader.Find("Sprites/Default");
                    if (!shader) throw new InvalidOperationException("Missing translucent ring shader");
                    var material = new Material(shader) { name = "Source race ring " + i };
                    material.color = new Color(DimColor.r, DimColor.g, DimColor.b, .4f);
                    renderer.sharedMaterial = material;
                    materials.Add(material);
                    rings.Add(go.transform);
                }
            }
            catch { Dispose(); throw; }
        }
        public void Tick(SourceRace state, double now)
        {
            for (int i = 0; i < rings.Count; ++i)
            {
                bool on = i == (state.Running ? state.Next : 0);
                var color = i == 0 ? StartColor : on ? CurrentColor : DimColor;
                float alpha = on ? .95f : i == 0 ? .7f : .4f;
                materials[i].color = new Color(color.r, color.g, color.b, alpha);
                float pulse = on ? 1 + .05f * Mathf.Sin((float)(now * 1000 / 140)) : 1;
                float scale = (float)course.Gates[i].Radius * pulse;
                rings[i].localScale = new Vector3(scale, scale, scale);
            }
        }
        public void Rebase(Func<V3, Vector3> relative)
        {
            for (int i = 0; i < rings.Count; ++i) if (rings[i]) rings[i].position = relative(course.Gates[i].Center);
        }
        public void Dispose()
        {
            foreach (var ring in rings) if (ring) { ring.gameObject.SetActive(false); OwnedUnityResources.Release(ring.gameObject); }
            foreach (var material in materials) OwnedUnityResources.Release(material);
            rings.Clear(); materials.Clear();
            OwnedUnityResources.Release(meshLarge);
            OwnedUnityResources.Release(meshSmall);
        }
    }
}
