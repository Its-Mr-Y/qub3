using System;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Optional enhanced-combat engine flame (browser _visualfx.js plume): an open noise-shaped
    // cone/cylinder, additive. One pooled object per ShipFxView slot; shared mesh and material.
    // A missing shader silently disables the effect.
    public sealed class ShipEnhancedEngineFlame : IDisposable
    {
        const int Radial = 12, Rings = 6;
        readonly Transform parent;
        readonly GameObject[] objects;
        readonly MeshRenderer[] renderers;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Mesh mesh;
        readonly Material material;
        bool disposed;

        public bool Available => material != null;

        public ShipEnhancedEngineFlame(Transform parent, int slots)
        {
            this.parent = parent;
            objects = new GameObject[slots];
            renderers = new MeshRenderer[slots];
            var shader = Resources.Load<Shader>("ShipEngineFlame");
            if (!shader || !shader.isSupported) return;
            material = new Material(shader) { name = "Enhanced engine flame" };
            mesh = BuildMesh();
        }

        // Source CylinderGeometry(0,1,1,12,6,true) rotated to the axis: base radius 1 at z=0,
        // apex at the far end. Unity ship rear is -z. uv.y is 0 at the base and 1 at the apex.
        static Mesh BuildMesh()
        {
            var m = new Mesh { name = "Enhanced engine flame cone" };
            int stride = Radial + 1;
            var v = new Vector3[stride * (Rings + 1)];
            var uv = new Vector2[v.Length];
            var tri = new int[Radial * Rings * 6];
            for (int r = 0; r <= Rings; r++)
            {
                float t = r / (float)Rings;
                for (int s = 0; s <= Radial; s++)
                {
                    float a = s / (float)Radial * Mathf.PI * 2;
                    v[r * stride + s] = new Vector3(Mathf.Sin(a) * (1 - t), Mathf.Cos(a) * (1 - t), -t);
                    uv[r * stride + s] = new Vector2(s / (float)Radial, t);
                }
            }
            int k = 0;
            for (int r = 0; r < Rings; r++)
                for (int s = 0; s < Radial; s++)
                {
                    int a = r * stride + s, b = a + 1, c = a + stride, d = c + 1;
                    tri[k++] = a; tri[k++] = b; tri[k++] = c;
                    tri[k++] = b; tri[k++] = d; tri[k++] = c;
                }
            m.vertices = v; m.uv = uv; m.triangles = tri;
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        public void Hide(int slot)
        {
            if (slot >= 0 && slot < objects.Length && objects[slot]) objects[slot].SetActive(false);
        }

        // sizeX/sizeZ match browser body geometry bounding-box dimensions (falling back to hullSize),
        // scaled into world units by hullSize; mount Y uses .2f * hullSize like the engine sprite.
        public void Draw(int slot, bool visible, Vector3 position, Quaternion rotation,
            float sizeX, float sizeZ, float hullSize,
            double throttle, bool boost, Color idle, Color boostColor, float socket, double exhaustTime)
        {
            if (disposed || material == null || slot < 0 || slot >= objects.Length) return;
            if (!visible) { Hide(slot); return; }
            if (!objects[slot])
            {
                var go = new GameObject("Enhanced engine flame " + slot, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(parent, false);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                objects[slot] = go; renderers[slot] = mr;
            }
            float w = (float)ShipEnhancedEngineFlameRules.WorldWidth(sizeX, boost, hullSize);
            float len = (float)ShipEnhancedEngineFlameRules.WorldLength(sizeZ, throttle, boost, hullSize);
            var go2 = objects[slot];
            go2.SetActive(true);
            go2.transform.SetPositionAndRotation(position + rotation * new Vector3(0, .2f * hullSize, -socket), rotation);
            go2.transform.localScale = new Vector3(w, w, len);
            block.SetColor("_Color", Color.Lerp(idle, boostColor, ShipEnhancedEngineFlameRules.ColorBlend(boost)));
            block.SetFloat("_Boost", boost ? 1 : 0);
            block.SetFloat("_ExhaustTime", (float)exhaustTime);
            renderers[slot].SetPropertyBlock(block);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            for (int i = 0; i < objects.Length; i++)
                if (objects[i]) { objects[i].SetActive(false); OwnedUnityResources.Release(objects[i]); }
            OwnedUnityResources.Release(mesh);
            OwnedUnityResources.Release(material);
        }
    }
}
