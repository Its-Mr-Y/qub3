using System.Collections.Generic;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Only add to directly generated per-view Voxels results, never to cached templates or clones.
    public sealed class OwnedUnityResources : MonoBehaviour
    {
        readonly HashSet<Mesh> meshes = new HashSet<Mesh>();

        public void CaptureMeshes()
        {
            foreach (var filter in GetComponentsInChildren<MeshFilter>(true))
                if (filter.sharedMesh)
                    meshes.Add(filter.sharedMesh);
        }

        public void ReleaseMeshes()
        {
            foreach (var mesh in meshes)
                Release(mesh);
            meshes.Clear();
        }

        void OnDestroy() => ReleaseMeshes();

        // Destroy is deferred in a player; immediate destruction is required for Edit-mode checks.
        public static void Release(Object resource)
        {
            if (!resource)
                return;
            if (Application.isPlaying)
                Destroy(resource);
            else
                DestroyImmediate(resource);
        }
    }
}
