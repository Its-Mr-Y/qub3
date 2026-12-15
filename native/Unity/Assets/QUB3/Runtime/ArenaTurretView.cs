using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // _partA.js turretMesh: owned presentation, no collision, physics, shot or repair.
    // Fixed-size reused slots; only the server's admitted tu row/event supplies pose.
    public sealed class ArenaTurretView : IDisposable
    {
        const int Capacity = 64;
        readonly GameObject root;
        readonly GameObject[] slots = new GameObject[Capacity];
        readonly int[] ids = new int[Capacity];
        readonly bool[] used = new bool[Capacity];
        readonly Transform[] heads = new Transform[Capacity];
        readonly V3[] positions = new V3[Capacity];
        Game heard;
        readonly Renderer[] cores = new Renderer[Capacity], fields = new Renderer[Capacity];
        readonly Mesh cube, sphere;
        readonly Material coreMaterial, fieldMaterial;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        bool disposed;
        static readonly Color Grey = new Color(107 / 255f, 114 / 255f, 128 / 255f);
        static readonly Color Repair = new Color(109 / 255f, 1, 160 / 255f, .045f);

        static Mesh Cube()
        {
            // Six original BoxGeometry faces; vertex separation keeps Lambert normals flat.
            var corners = new[] { new Vector3(-.5f,-.5f,-.5f), new Vector3(.5f,-.5f,-.5f),
                new Vector3(-.5f,.5f,-.5f), new Vector3(.5f,.5f,-.5f),
                new Vector3(-.5f,-.5f,.5f), new Vector3(.5f,-.5f,.5f),
                new Vector3(-.5f,.5f,.5f), new Vector3(.5f,.5f,.5f) };
            int[,] faces = { {4,5,6,7}, {1,0,3,2}, {0,4,2,6}, {5,1,7,3}, {6,7,2,3}, {0,1,4,5} };
            var vertices = new Vector3[24]; var triangles = new int[36]; var colors = new Color[24];
            for (int f = 0; f < 6; f++)
            {
                for (int i = 0; i < 4; i++) { vertices[f*4+i] = corners[faces[f,i]]; colors[f*4+i] = Color.white; }
                int n = f * 6, v = f * 4;
                triangles[n] = v; triangles[n+1] = v+1; triangles[n+2] = v+2;
                triangles[n+3] = v+1; triangles[n+4] = v+3; triangles[n+5] = v+2;
            }
            var mesh = new Mesh { name = "Original turret box (shared)" };
            mesh.vertices = vertices; mesh.colors = colors; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        }
        static Mesh Sphere()
        {
            const int major = 24, minor = 16;
            var vertices = new Vector3[(major + 1)*(minor + 1)];
            var normals = new Vector3[vertices.Length];
            var triangles = new int[major*minor*6]; var colors = new Color[vertices.Length];
            for (int i = 0; i <= major; i++)
                for (int j = 0; j <= minor; j++)
                {
                    double a = i * 2 * Math.PI / major, b = j * Math.PI / minor;
                    int index = i * (minor + 1) + j;
                    var dir = new Vector3((float)(Math.Sin(b) * Math.Cos(a)),
                        (float)Math.Cos(b), (float)(Math.Sin(b) * Math.Sin(a)));
                    vertices[index] = dir * (float)ArenaTurretPresentation.RepairRadius;
                    normals[index] = dir;
                    colors[index] = Color.white;
                }
            int k = 0;
            for (int i = 0; i < major; i++)
                for (int j = 0; j < minor; j++)
                {
                    // Clockwise outward winding so BackSide (Cull Front) renders only the far hemisphere.
                    int v = i*(minor+1)+j, w = v+minor+1;
                    triangles[k++] = v; triangles[k++] = w; triangles[k++] = v+1;
                    triangles[k++] = w; triangles[k++] = w+1; triangles[k++] = v+1;
                }
            var mesh = new Mesh { name = "Original allied turret repair field (shared)" };
            mesh.vertices = vertices; mesh.normals = normals; mesh.triangles = triangles; mesh.colors = colors;
            mesh.RecalculateBounds(); return mesh;
        }
        Renderer Part(Transform parent, string name, Mesh mesh, Material material, Vector3 scale, Vector3 offset)
        {
            var o = new GameObject(name);
            o.transform.SetParent(parent, false);
            o.transform.localPosition = offset; o.transform.localScale = scale;
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = o.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            return renderer;
        }
        Renderer Body(Transform parent, string name, Vector3 scale, Vector3 offset)
        {
            var renderer = Part(parent, name, cube, OriginalArt.Lit, scale, offset);
            block.Clear(); block.SetColor("_Color", Grey); renderer.SetPropertyBlock(block);
            return renderer;
        }
        void Slot(int index)
        {
            var o = new GameObject("Original Engineer turret (pooled)");
            o.transform.SetParent(root.transform, false);
            Body(o.transform, "Base 3.2 × 1.2 × 3.2",
                new Vector3((float)ArenaTurretPresentation.BaseWidth,(float)ArenaTurretPresentation.BaseHeight,(float)ArenaTurretPresentation.BaseWidth), Vector3.zero);
            var head = new GameObject("Source rotating head").transform;
            head.SetParent(o.transform, false); head.localPosition = new Vector3(0,(float)ArenaTurretPresentation.HeadHeight,0);
            heads[index] = head;
            cores[index] = Part(head, "Team core 1.8 × 1.4 × 1.8", cube, coreMaterial,
                new Vector3((float)ArenaTurretPresentation.CoreWidth,(float)ArenaTurretPresentation.CoreHeight,(float)ArenaTurretPresentation.CoreWidth), Vector3.zero);
            Body(head, "Barrel .5 × .5 × 3.2",
                new Vector3((float)ArenaTurretPresentation.BarrelWidth,(float)ArenaTurretPresentation.BarrelWidth,(float)ArenaTurretPresentation.BarrelDepth), new Vector3(0,0,-(float)ArenaTurretPresentation.BarrelOffset));
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 })
                {
                    var leg = Body(o.transform, "Inward support .5 × .5 × 2.4",
                        new Vector3((float)ArenaTurretPresentation.LegWidth,(float)ArenaTurretPresentation.LegWidth,(float)ArenaTurretPresentation.LegDepth), new Vector3(x*(float)ArenaTurretPresentation.LegOffset,(float)ArenaTurretPresentation.LegHeight,z*(float)ArenaTurretPresentation.LegOffset));
                    leg.transform.localRotation = Quaternion.LookRotation(
                        new Vector3(-x*(float)ArenaTurretPresentation.LegOffset,-1.6f,-z*(float)ArenaTurretPresentation.LegOffset));
                }
            fields[index] = Part(o.transform, "Ally repair radius 90", sphere, fieldMaterial,
                Vector3.one, Vector3.zero);
            fields[index].shadowCastingMode = ShadowCastingMode.Off;
            fields[index].receiveShadows = false;
            o.SetActive(false); slots[index] = o;
        }
        public ArenaTurretView(Transform parent)
        {
            root = new GameObject("Original server turrets (no colliders)"); root.SetActive(false);
            try
            {
                root.transform.SetParent(parent, false);
                cube = Cube(); sphere = Sphere();
                var coreShader = Shader.Find("QUB3/FishingBasic");
                var fieldShader = Shader.Find("QUB3/CreatureTransparent");
                if (!coreShader || !fieldShader) throw new InvalidOperationException("Missing shipping turret shader");
                coreMaterial = new Material(coreShader) { name = "Source turret core (owned)" };
                fieldMaterial = new Material(fieldShader) { name = "Source ally repair field (owned)" };
                fieldMaterial.SetColor("_Color", new Color(Repair.r, Repair.g, Repair.b, (float)ArenaTurretPresentation.RepairOpacity));
                fieldMaterial.SetFloat("_Unlit", 1f);
                fieldMaterial.SetInt("_Cull", (int)CullMode.Front);
                root.SetActive(true);
            }
            catch { Dispose(); throw; }
        }
        void Listen(Game game)
        {
            if (ReferenceEquals(heard, game)) return;
            if (heard != null) heard.RemoteEventAccepted -= OnEvent;
            heard = game;
            if (heard != null) heard.RemoteEventAccepted += OnEvent;
        }
        // Browser 'tf': the turret head turns to the shot. ['tf', id, [origin], [velocity]]
        void OnEvent(Newtonsoft.Json.Linq.JArray e)
        {
            if (disposed || e == null || e.Count != 4 || e[0]?.Type != Newtonsoft.Json.Linq.JTokenType.String
                || (string)e[0] != "tf" || e[1]?.Type != Newtonsoft.Json.Linq.JTokenType.Integer
                || !(e[2] is Newtonsoft.Json.Linq.JArray o) || o.Count != 3
                || !(e[3] is Newtonsoft.Json.Linq.JArray v) || v.Count != 3) return;
            long id = (long)e[1];
            for (int i = 0; i < Capacity; i++)
            {
                if (!used[i] || ids[i] != id) continue;
                try
                {
                    var head = positions[i] + new V3(0, ArenaTurretPresentation.HeadHeight, 0);
                    var aim = new V3((double)o[0] + (double)v[0], (double)o[1] + (double)v[1], (double)o[2] + (double)v[2]);
                    var direction = WorldView.Position(aim - head);
                    // The barrel points down the head's local -Z (browser +Z, mirrored).
                    if (direction.sqrMagnitude > 1e-6f) heads[i].rotation = Quaternion.LookRotation(-direction);
                }
                catch (Exception) { } // cosmetic only; never break packet handling
                return;
            }
        }
        public void Tick(Game game, WorldView view)
        {
            if (disposed || !root || view == null) return;
            Listen(game);
            bool admitted = ArenaTurretPresentation.CanShow(game?.Matches, game, false);
            var rows = admitted ? game.Turrets : null;
            for (int i = 0; i < Capacity; i++) { used[i] = false; if (slots[i]) slots[i].SetActive(false); }
            if (rows == null) return;
            for (int k = 0; k < rows.Count && k < Capacity; k++)
            {
                var u = rows[k];
                if (!ArenaTurretPresentation.CurrentOwner(u, game)) continue;
                int index = -1;
                for (int i = 0; i < Capacity; i++) if (slots[i] && !used[i] && ids[i] == u.Id) { index = i; break; }
                if (index < 0) for (int i = 0; i < Capacity; i++)
                {
                    if (used[i]) continue;
                    bool reserved = false;
                    if (slots[i]) for (int r = 0; r < rows.Count; r++)
                        if (ids[i] == rows[r].Id && ArenaTurretPresentation.CurrentOwner(rows[r], game))
                        { reserved = true; break; }
                    if (!reserved) { index = i; break; }
                }
                if (index < 0) continue;
                if (!slots[index]) Slot(index);
                if (ids[index] != u.Id) heads[index].localRotation = Quaternion.identity;
                positions[index] = u.Position;
                ids[index] = u.Id; used[index] = true;
                slots[index].transform.position = view.Relative(u.Position);
                block.Clear(); block.SetColor("_Color", u.Team == game.TurretViewerTeam
                    ? OriginalArt.ColorOf("#3ee8d2") : OriginalArt.ColorOf("#ff5a4c"));
                cores[index].SetPropertyBlock(block);
                fields[index].gameObject.SetActive(u.Team == game.TurretViewerTeam);
                slots[index].SetActive(true);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Listen(null);
            if (root) root.SetActive(false);
            OwnedUnityResources.Release(root); OwnedUnityResources.Release(cube);
            OwnedUnityResources.Release(sphere); OwnedUnityResources.Release(coreMaterial);
            OwnedUnityResources.Release(fieldMaterial);
        }
    }
}
