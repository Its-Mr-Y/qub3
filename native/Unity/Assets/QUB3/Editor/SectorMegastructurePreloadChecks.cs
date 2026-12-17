using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    // Exercises the actual nine constructors, cache reuse, mutable Crucible teardown,
    // and final owned-resource disposal without opening a network session.
    public static class SectorMegastructurePreloadChecks
    {
        static readonly string[] Sectors =
        {
            "haven", "quarry", "abyss", "drift", "foundry", "reach", "rim", "crucible", "strike",
        };

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("Sector megastructure preload: " + message);
        }

        static void RequireReachSideGatesClear(NativeZoneLandmarks landmarks)
        {
            // Gate centers are authoritative source coordinates transformed to Unity.
            // Test generated triangles, not only box origins: the old upper deck reached
            // into the bottom/outer edge of each 44m visual ring.
            landmarks.ActivateSectorForEditorChecks("reach");
            try
            {
                var holder = landmarks.ActiveHolderForEditorChecks;
                Require(holder, "Reach holder missing");
                foreach (var filter in holder.GetComponentsInChildren<MeshFilter>(true))
                {
                    var mesh = filter.sharedMesh;
                    if (!mesh) continue;
                    var vertices = mesh.vertices;
                    var triangles = mesh.triangles;
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]],
                            c = vertices[triangles[i + 2]];
                        float minY = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                        float maxY = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                        float minZ = Mathf.Min(a.z, Mathf.Min(b.z, c.z));
                        float maxZ = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (maxY < 16f || minY > 104f || maxZ < -1064f || minZ > -976f)
                            continue;
                        float minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x));
                        float maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                        Require(maxX < 1706f || minX > 1794f,
                            "Reach art intersects positive side-gate volume in " + mesh.name);
                        Require(maxX < -1794f || minX > -1706f,
                            "Reach art intersects negative side-gate volume in " + mesh.name);
                    }
                }
            }
            finally { landmarks.Clear(); }
        }

        public static void Run()
        {
            Require(!EditorApplication.isPlaying, "must run in Edit mode");
            GameObject host = null;
            try
            {
                host = new GameObject("Sector megastructure preload check");
                var landmarks = host.AddComponent<NativeZoneLandmarks>();
                landmarks.BeginPreload();
                for (int i = 0; i < Sectors.Length; i++)
                    landmarks.AdvancePreloadForEditorChecks();
                Require(landmarks.PreloadError == null && landmarks.CachedCountForEditorChecks == Sectors.Length,
                    "all nine constructors must prepare exactly one cached instance");

                var cachedMeshes = host.GetComponentsInChildren<MeshFilter>(true)
                    .Select(f => f.sharedMesh).Where(m => m).Distinct().ToArray();
                var cachedMaterials = host.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().ToArray();
                Require(cachedMeshes.Length >= Sectors.Length && cachedMaterials.Length >= Sectors.Length,
                    "cache has no generated meshes/materials");
                RequireReachSideGatesClear(landmarks);

                for (int i = 0; i < CurrentSectorResources.Names.Count; i++)
                    landmarks.AdvancePreloadForEditorChecks();
                Require(landmarks.PreloadReady, "static resources and all nine landmarks must be ready");

                // A second visit must reactivate the same objects. Crucible may create
                // separate warfront objective art, which must be released by Clear().
                var firstHolders = new Dictionary<string, GameObject>();
                for (int visit = 0; visit < 2; visit++)
                foreach (string sector in Sectors)
                {
                    var beforeMeshes = new HashSet<Mesh>(Resources.FindObjectsOfTypeAll<Mesh>());
                    var beforeMaterials = new HashSet<Material>(Resources.FindObjectsOfTypeAll<Material>());
                    landmarks.ActivateSectorForEditorChecks(sector);
                    var holder = landmarks.ActiveHolderForEditorChecks;
                    Require(holder && holder.activeInHierarchy, sector + " prepared holder inactive on entry");
                    if (visit == 0) firstHolders.Add(sector, holder);
                    else Require(firstHolders[sector] == holder, sector + " constructed a second instance");
                    var temporaryMeshes = Resources.FindObjectsOfTypeAll<Mesh>()
                        .Where(m => !beforeMeshes.Contains(m)).ToArray();
                    var temporaryMaterials = Resources.FindObjectsOfTypeAll<Material>()
                        .Where(m => !beforeMaterials.Contains(m)).ToArray();
                    landmarks.Clear();
                    Require(!holder.activeInHierarchy && landmarks.CachedCountForEditorChecks == Sectors.Length,
                        sector + " cache did not survive Clear");
                    Require(temporaryMeshes.All(m => !m) && temporaryMaterials.All(m => !m),
                        sector + " active-only resource survived Clear");
                }

                landmarks.DisposePreload();
                Require(landmarks.CachedCountForEditorChecks == 0, "cache not emptied on teardown");
                Require(cachedMeshes.All(m => !m) && cachedMaterials.All(m => !m),
                    "generated mesh/material survived cache teardown");
                Require(firstHolders.Values.All(h => !h), "prepared holder survived cache teardown");
            }
            finally
            {
                if (host) UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
