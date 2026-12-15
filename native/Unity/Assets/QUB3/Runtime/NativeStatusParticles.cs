using System;
using System.Collections.Generic;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Separate presentation-only status pool. Five bounded opaque draw calls,
    // regardless of the count of source status cubes. No shared ship/engine pools.
    public sealed class NativeStatusParticles : IDisposable
    {
        static readonly int[] Colors = { 0xff9a3d, 0xff8a3d, 0x55595f, 0x5fb4ff, 0x6dffa0 };
        static readonly Vector3[] Corners = {
            new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),
            new Vector3(.5f,.5f,-.5f),new Vector3(-.5f,.5f,-.5f),
            new Vector3(-.5f,-.5f,.5f),new Vector3(.5f,-.5f,.5f),
            new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f) };
        static readonly int[] Faces = { 0,2,1,0,3,2,4,5,6,4,6,7,
            0,1,5,0,5,4,1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7 };
        readonly SourceStatusParticleField field = new SourceStatusParticleField();
        readonly Mesh[] meshes = new Mesh[Colors.Length];
        readonly Material[] materials = new Material[Colors.Length];
        readonly List<Vector3>[] vertices = new List<Vector3>[Colors.Length];
        readonly List<int>[] triangles = new List<int>[Colors.Length];
        bool disposed;
        public int ActiveCount => field.Count;

        public NativeStatusParticles()
        {
            // Browser _partA.js uses opaque, unlit BoxGeometry, not additive engine FX.
            // A dynamically batched mesh avoids relying on built-in shader instancing.
            var shader = Resources.Load<Shader>("Shaders/FishingBasic");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing retained opaque source-color shader");
            try
            {
                for (int i = 0; i < Colors.Length; i++)
                {
                    meshes[i] = new Mesh { name = "Source status cubes " + i };
                    meshes[i].MarkDynamic();
                    vertices[i] = new List<Vector3>(SourceStatusParticlePolicy.Capacity * Corners.Length);
                    triangles[i] = new List<int>(SourceStatusParticlePolicy.Capacity * Faces.Length);
                    int rgb = Colors[i];
                    materials[i] = new Material(shader) { name = "Source status " + rgb.ToString("x6"),
                        color = new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f,
                            (rgb & 255) / 255f) };
                }
            }
            catch { Dispose(); throw; }
        }
        static int Group(int color)
        {
            for (int i = 0; i < Colors.Length; i++) if (Colors[i] == color) return i;
            throw new InvalidOperationException("Unknown source status color");
        }
        public void BeginFrame(double browserDt) { if (!disposed) field.BeginFrame(browserDt); }
        public void Offer(int id, object actor, int generation, long worldEpoch, int mid, int spawn,
            string geometryKey, int stage, bool alive, bool visible, double radius,
            V3? smokePosition, V3 skillPosition, V3? velocity, bool lowQuality,
            double? siegeSeconds, double? repairSeconds, double? bulwarkSeconds)
        {
            if (!disposed) field.Offer(id, actor, generation, worldEpoch, mid, spawn,
                geometryKey, stage, alive, visible, radius, smokePosition, skillPosition, velocity,
                lowQuality, siegeSeconds, repairSeconds, bulwarkSeconds);
        }
        public void Hide(int id) { if (!disposed) field.Hide(id); }
        public void Clear() { if (!disposed) field.Clear(); }
        public void EndFrame(WorldView view)
        {
            if (disposed) return;
            field.EndFrame();
            if (view == null || !view.FlightCamera || !view.FlightCamera.gameObject.activeInHierarchy) return;
            for (int g = 0; g < Colors.Length; g++) { vertices[g].Clear(); triangles[g].Clear(); }
            for (int i = 0; i < field.Count; i++)
            {
                var p = field.Get(i);
                int g = Group(p.Color);
                var verts = vertices[g];
                int offset = verts.Count;
                double age = p.Max - p.Life;
                float scale = (float)SourceStatusParticlePolicy.Scale(p.Size, p.Life, p.Max);
                if (scale <= 0) continue;
                var rotation = Quaternion.Euler((float)(-age * p.Ax * Mathf.Rad2Deg),
                    (float)(-age * p.Ay * Mathf.Rad2Deg), 0);
                Vector3 center = view.Relative(p.Position);
                foreach (Vector3 corner in Corners) verts.Add(center + rotation * (corner * scale));
                foreach (int index in Faces) triangles[g].Add(offset + index);
            }
            for (int g = 0; g < Colors.Length; g++)
            {
                if (vertices[g].Count == 0) continue;
                var mesh = meshes[g];
                mesh.Clear(false);
                mesh.SetVertices(vertices[g]);
                mesh.SetTriangles(triangles[g], 0, false);
                mesh.RecalculateBounds();
                Graphics.DrawMesh(mesh, Matrix4x4.identity, materials[g], 0, view.FlightCamera,
                    0, null, ShadowCastingMode.Off, false);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            field.Clear();
            foreach (var mesh in meshes) if (mesh) OwnedUnityResources.Release(mesh);
            foreach (var material in materials) if (material) OwnedUnityResources.Release(material);
            foreach (var list in vertices) list?.Clear();
            foreach (var list in triangles) list?.Clear();
        }
    }
}
