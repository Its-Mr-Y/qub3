using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Browser remesh(): when a ship's damage stage rises, the newly cut hull voxels fly off as
    // coloured cubes (life 1.2-2.2 s, speed 8-22, drag .3) and 8 orange sparks burst from the centre.
    // Presentation only; driven by SectorActorVisual.Configure on accepted stage changes.
    // Shortcuts: world-space cubes parented to the actor's parent (inherits .6 x observed ship velocity),
    // shared lit/glow vertex-colour materials, pooled GameObjects (cap 160).
    public sealed class NativeNpcDamageDebris : MonoBehaviour
    {
        const int Cap = 160;
        sealed class P { public Transform T; public Vector3 V, Spin; public float Life, Max, Drag, Size; }
        static NativeNpcDamageDebris instance;
        static readonly Dictionary<int, Mesh> Cubes = new Dictionary<int, Mesh>();
        readonly List<P> live = new List<P>();
        readonly Stack<P> free = new Stack<P>();
        Transform parentRoot;

        static Mesh CubeOf(Color c)
        {
            var c32 = (Color32)c;
            int k = c32.r | c32.g << 8 | c32.b << 16;
            if (Cubes.TryGetValue(k, out var m) && m) return m;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m = UnityEngine.Object.Instantiate(cube.GetComponent<MeshFilter>().sharedMesh);
            if (Application.isPlaying) Destroy(cube); else DestroyImmediate(cube);
            var cols = new Color32[m.vertexCount];
            for (int i = 0; i < cols.Length; i++) cols[i] = c32;
            m.colors32 = cols;
            m.name = "NPC debris cube " + k;
            Cubes[k] = m;
            return m;
        }

        public static void Emit(Transform parent, Vector3 world, Vector3 dir, float speed, float life,
            float size, Color color, float drag, bool glow, Vector3 inherit = default)
        {
            if (!Application.isPlaying) return;
            if (!instance)
            {
                var go = new GameObject("NPC damage debris");
                instance = go.AddComponent<NativeNpcDamageDebris>();
            }
            if (parent && instance.parentRoot != parent)
            {
                instance.parentRoot = parent;
                instance.transform.SetParent(parent, false);
            }
            instance.Add(world, dir * speed + inherit, life, size, color, drag, glow);
        }

        void Add(Vector3 world, Vector3 v, float life, float size, Color color, float drag, bool glow, Vector3 inherit = default)
        {
            P p;
            if (free.Count > 0) p = free.Pop();
            else if (live.Count < Cap)
            {
                var go = new GameObject("debris");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>();
                go.AddComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                p = new P { T = go.transform };
            }
            else { p = live[0]; live.RemoveAt(0); }
            p.T.gameObject.SetActive(true);
            p.T.GetComponent<MeshFilter>().sharedMesh = CubeOf(color);
            p.T.GetComponent<MeshRenderer>().sharedMaterial = glow ? OriginalArt.Glow : OriginalArt.Lit;
            p.T.position = world;
            p.T.localScale = Vector3.one * size;
            p.V = v; p.Spin = UnityEngine.Random.insideUnitSphere * 240f;
            p.Life = p.Max = life; p.Drag = drag; p.Size = size;
            live.Add(p);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var p = live[i];
                p.Life -= dt;
                if (p.Life <= 0)
                {
                    p.T.gameObject.SetActive(false);
                    free.Push(p);
                    live.RemoveAt(i);
                    continue;
                }
                p.V *= Mathf.Exp(-p.Drag * dt);
                p.T.position += p.V * dt;
                p.T.Rotate(p.Spin * dt);
                p.T.localScale = Vector3.one * (p.Size * Mathf.Clamp01(p.Life / p.Max * 2f));
            }
        }

        // Cut keys that are newly removed going from prevStage to stage (browser cutSet difference).
        public static List<string> NewCuts(string hull, int prevStage, int stage, Vector3 inherit = default)
        {
            var result = new List<string>();
            var cuts = OriginalArt.Catalog["ships"]?[hull]?["cuts"] as JArray;
            if (cuts == null) return result;
            NpcDamageCuts.NewRange(cuts.Count, prevStage, stage, out int had, out int gone);
            for (int i = had; i < gone; i++) result.Add((string)cuts[i]);
            return result;
        }

        public static void Burst(Transform model, Transform parent, JObject loadout, int prevStage, int stage, Vector3 inherit = default)
        {
            if (!Application.isPlaying || !model || loadout == null) return;
            string hull = (string)loadout["hull"];
            if (OriginalArt.Catalog["ships"]?[hull] == null) return;
            var vox = (JArray)OriginalArt.Catalog["ships"][hull]["vox"];
            float voxel = (float)OriginalArt.Catalog["voxelSize"];
            float hullSize = (float)OriginalArt.Catalog["hulls"][hull]["size"];
            int paint = (int?)loadout["paint"] ?? 0;
            var pc = OriginalArt.ColorOf((string)OriginalArt.Catalog["paints"][paint][1]);
            var dark = OriginalArt.ColorOf("#2c3139");
            var cuts = new HashSet<string>(NewCuts(hull, prevStage, stage));
            if (cuts.Count == 0) return;
            Vector3 center = model.position;
            foreach (JArray v in vox)
            {
                if (!cuts.Contains((int)v[0] + "," + (int)v[1] + "," + (int)v[2])) continue;
                var local = new Vector3((int)v[0] * voxel - voxel / 2, (int)v[1] * voxel - voxel / 2,
                    -((int)v[2] * voxel - voxel / 2));
                var world = model.TransformPoint(local);
                var dir = (world - center).normalized;
                if (dir.sqrMagnitude < .01f) dir = UnityEngine.Random.onUnitSphere;
                Emit(parent, world, dir, UnityEngine.Random.Range(8f, 22f), UnityEngine.Random.Range(1.2f, 2.2f),
                    voxel * hullSize, UnityEngine.Random.value < .5f ? pc : dark, .3f, false, inherit);
            }
            var spark = OriginalArt.ColorOf("#ffc070");
            for (int i = 0; i < 8; i++)
                Emit(parent, center, UnityEngine.Random.onUnitSphere, UnityEngine.Random.Range(10f, 30f), .4f,
                    .5f, spark, 1.5f, true, inherit);
        }
    }
}
