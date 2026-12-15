using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Source-colored cube burst from accepted ship death only. Never generates death/hit authority.
    // One dynamic mesh and 48 reusable flashes; no GameObject/material allocation per event.
    public sealed class NativeDeathParticles : IDisposable
    {
        readonly SourceDeathParticlePolicy policy = new SourceDeathParticlePolicy();
        readonly NativeFlashPool flashes;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly Material material;
        readonly MeshRenderer renderer;
        readonly Vector3[] vertices = new Vector3[SourceDeathParticlePolicy.ParticleCapacity * 24];
        readonly Vector3[] normals = new Vector3[SourceDeathParticlePolicy.ParticleCapacity * 24];
        readonly Color[] colors = new Color[SourceDeathParticlePolicy.ParticleCapacity * 24];
        readonly int[] triangles = new int[SourceDeathParticlePolicy.ParticleCapacity * 36];
        static readonly Vector3[] Cube = {
            new Vector3(-.5f,-.5f,-.5f), new Vector3(-.5f,.5f,-.5f), new Vector3(.5f,.5f,-.5f), new Vector3(.5f,-.5f,-.5f),
            new Vector3(.5f,-.5f,.5f), new Vector3(.5f,.5f,.5f), new Vector3(-.5f,.5f,.5f), new Vector3(-.5f,-.5f,.5f),
            new Vector3(-.5f,-.5f,.5f), new Vector3(-.5f,.5f,.5f), new Vector3(-.5f,.5f,-.5f), new Vector3(-.5f,-.5f,-.5f),
            new Vector3(.5f,-.5f,-.5f), new Vector3(.5f,.5f,-.5f), new Vector3(.5f,.5f,.5f), new Vector3(.5f,-.5f,.5f),
            new Vector3(-.5f,.5f,-.5f), new Vector3(-.5f,.5f,.5f), new Vector3(.5f,.5f,.5f), new Vector3(.5f,.5f,-.5f),
            new Vector3(-.5f,-.5f,.5f), new Vector3(-.5f,-.5f,-.5f), new Vector3(.5f,-.5f,-.5f), new Vector3(.5f,-.5f,.5f)
        };
        static readonly Vector3[] FaceNormals = { Vector3.back, Vector3.forward,
            Vector3.left, Vector3.right, Vector3.up, Vector3.down };
        bool disposed;
        public SourceDeathParticlePolicy Policy => policy;
        public NativeDeathParticles()
        {
            var shader = Shader.Find("QUB3/OriginalVertexGlow");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing supported unlit source-color shader");
            root = new GameObject("Accepted voxel death debris (1600)");
            try
            {
                mesh = new Mesh { name = "Source death colored voxels" };
                mesh.MarkDynamic();
                material = new Material(shader) { name = "Death voxel source unlit color" };
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = root.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off; // browser particles are ordinary BasicMaterial, no shadows
                renderer.receiveShadows = false;
                renderer.enabled = false;
                flashes = new NativeFlashPool();
            }
            catch { Dispose(); throw; }
        }
        // Exactly browser shipGeo(...).all, including stage cuts and palette/finish jitter.
        // This copies source data BEFORE remesh/despawn; never sample lit mesh triangles/UVs.
        public static IReadOnlyList<SourceDeathParticlePolicy.Voxel> Snapshot(
            JObject loadout, int stage, Color team, bool capital)
        {
            if (capital) return Array.Empty<SourceDeathParticlePolicy.Voxel>(); // buildCapital.userData.all=[]
            if (loadout == null || stage < 0 || stage > 3) throw new ArgumentException("Accepted source loadout/stage required");
            var catalog = OriginalArt.Catalog;
            string hull = (string)loadout["hull"];
            if (catalog["hulls"]?[hull] == null) throw new ArgumentException("Unknown source hull");
            var result = new List<SourceDeathParticlePolicy.Voxel>();
            var source = catalog["ships"]?[hull];
            if (source == null) throw new ArgumentException("Missing original voxels");
            var cuts = (JArray)source["cuts"];
            var removed = new HashSet<string>();
            for (int i=0;i<Math.Floor(cuts.Count * .1 * stage);i++) removed.Add((string)cuts[i]);
            int paint = (int?)loadout["paint"] ?? 0, trim = (int?)loadout["trim"] ?? 6,
                engine = (int?)loadout["eng"] ?? 0;
            string weapon = (string)loadout["wep"] ?? "laser";
            Color pc = OriginalArt.ColorOf((string)catalog["paints"][paint][1]),
                dc = OriginalArt.ColorOf((string)catalog["paints"][trim][1]);
            foreach (JArray v in (JArray)source["vox"])
            {
                int x = (int)v[0], y = (int)v[1], z = (int)v[2];
                if (removed.Contains(x+","+y+","+z)) continue;
                string shade = (string)v[3];
                Color c = pc;
                switch (shade)
                {
                    case "d": c = dc; break;
                    case "g": case "s": c = team; break;
                    case "e": c = OriginalArt.ColorOf((string)catalog["engines"][engine][1]); break;
                    case "w": c = OriginalArt.ColorOf((string)catalog["weapons"][weapon]["col"]); break;
                    case "l": c = pc * .68f; break;
                    case "m": c = Color.LerpUnclamped(dc, OriginalArt.ColorOf("#9aa3ad"), .45f); break;
                    case "k": c = Color.LerpUnclamped(dc, OriginalArt.ColorOf("#06080b"), .55f); break;
                }
                int pi = shade == "p" || shade == "l" ? paint
                    : shade == "d" || shade == "m" ? trim : -1;
                var painted = pi < 0 ? null : (JArray)catalog["paints"][pi];
                string finishId = painted != null && painted.Count > 2 ? (string)painted[2] : null;
                var finish = finishId == null ? null : catalog["finishes"][finishId];
                if ((bool?)finish?["patterned"] == true)
                {
                    double vein = Math.Sin(z * .7 + Math.Abs(x) * .85 + y * .28);
                    bool stencil = finishId == "squadStencil";
                    int tier = (int)finish["tier"];
                    string accent = stencil ? "#ffc278" : (string)finish["family"] == "pearlCase"
                        ? "#b8ffed" : tier == 4 ? "#ffb24e" : "#a5d6ff";
                    float blend = stencil ? (vein > .55 ? .85f : 0)
                        : tier == 4 ? (float)Math.Max(0, vein - .62) * 2.3f
                        : (float)((1 + vein) * .09 * (tier - 1));
                    c = Color.LerpUnclamped(c, OriginalArt.ColorOf(accent), blend);
                }
                c *= 1 + ((int)(OriginalArt.Hash(x,y,z)%7)-3) * .015f;
                result.Add(new SourceDeathParticlePolicy.Voxel(x,y,z,c.r,c.g,c.b));
            }
            return result.AsReadOnly();
        }
        public void Bind(int generation, long epoch, int mid) => policy.Bind(generation, epoch, mid);
        public bool Accept(SourceDeathParticlePolicy.Death death,
            IReadOnlyList<SourceDeathParticlePolicy.Voxel> voxels,
            SourceDeathParticlePolicy.Quality quality, Func<double> random) =>
            policy.Accept(death, voxels, quality, random);
        public void Draw(WorldView view, Camera camera, double dt)
        {
            if (disposed || view == null) return;
            policy.Tick(dt);
            int count = policy.ParticleCount;
            renderer.enabled = count > 0 && camera;
            if (renderer.enabled)
            {
                for (int i=0;i<count;i++)
                {
                    var p = policy.GetParticle(i);
                    var age = p.Max - p.Life;
                    // Browser Object3D Euler rotation, reflected from +Z source into -Z Unity.
                    var rotation = Quaternion.Euler((float)(-age*p.Ax*Mathf.Rad2Deg),
                        (float)(-age*p.Ay*Mathf.Rad2Deg), 0);
                    float size = (float)(p.Size * Math.Min(1, p.Life / p.Max * 1.6));
                    var center = view.Relative(p.Position);
                    var color = new Color((float)p.R,(float)p.G,(float)p.B);
                    for (int face=0; face<6; face++)
                    for (int corner=0; corner<4; corner++)
                    {
                        int index=i*24+face*4+corner;
                        vertices[index]=center+rotation*(Cube[face*4+corner]*size);
                        normals[index]=rotation*FaceNormals[face];
                        colors[index]=color;
                    }
                    for (int face=0; face<6; face++)
                    {
                        int a=i*24+face*4, k=i*36+face*6;
                        triangles[k]=a; triangles[k+1]=a+1; triangles[k+2]=a+2;
                        triangles[k+3]=a; triangles[k+4]=a+2; triangles[k+5]=a+3;
                    }
                }
                mesh.Clear();
                mesh.SetVertices(vertices, 0, count*24);
                mesh.SetNormals(normals, 0, count*24);
                mesh.SetColors(colors, 0, count*24);
                mesh.SetTriangles(triangles, 0, count*36, 0);
                mesh.RecalculateBounds();
            }
            flashes.Draw(policy, view, camera);
        }
        public void Clear()
        {
            policy.Clear();
            if (renderer) renderer.enabled=false;
            flashes?.Clear();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed=true; Clear();
            flashes?.Dispose();
            if (root) OwnedUnityResources.Release(root);
            if (mesh) OwnedUnityResources.Release(mesh);
            if (material) OwnedUnityResources.Release(material);
        }
    }
}
