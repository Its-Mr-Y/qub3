using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // WorldView-owned orchestration, not a world generator/collider or an asteroid mesher.
    // Surface colors, exposure and coarse rules belong exclusively to SectorVoxelMeshBuilder.
    public sealed class SectorView
    {
        sealed class Rock
        {
            public Body Source;
            public GameObject Root, Coarse, Fine;
            public int Revision;
            public int FineRevision = -1;
        }

        readonly List<Rock> rocks = new List<Rock>();
        readonly float voxelSize;
        readonly bool arena;
        int nextRock;
        V3 origin;
        NativeVisualQuality visualQuality = NativeVisualQuality.High;
        public NativeVisualQuality VisualQuality
        {
            get => visualQuality;
            set => visualQuality = value < NativeVisualQuality.Low || value > NativeVisualQuality.High
                ? NativeVisualQuality.High : value;
        }
        public int FineDistance => visualQuality == NativeVisualQuality.Low ? 320
            : visualQuality == NativeVisualQuality.Medium ? 560 : 820;
        public bool InitialReady => nextRock == rocks.Count;
        public int InitialCompleted => nextRock;
        public int InitialTotal => rocks.Count;

        public SectorView(World world, GameObject root, string sector)
        {
            if (sector == "hub") throw new InvalidDataException("Hub has no source asteroid field");
            voxelSize = (float)world.VoxelSize;
            arena = world.CompetitiveArena && CompetitiveMatchState.Arena(sector);
            if (voxelSize <= 0 || voxelSize > 8 || !root)
                throw new InvalidDataException("Invalid authoritative asteroid size/root");
            foreach (var body in world.Bodies)
            {
                if (body.SourceKind != "asteroid") continue;
                if (body.Kind != "voxels" || body.Tint < 0 || body.Tint > 3
                    || body.Voxels.Count % 4 != 0)
                    throw new InvalidDataException("Asteroid needs real server voxels and source tint");
                var obj = new GameObject("Authoritative asteroid " + body.Id);
                obj.transform.SetParent(root.transform, false);
                rocks.Add(new Rock { Source = body, Root = obj });
            }
            Rebase(new V3());
        }

        public void Rebase(V3 newOrigin)
        {
            origin = newOrigin;
            foreach (var rock in rocks)
            {
                var p = rock.Source.Position;
                rock.Root.transform.localPosition = new Vector3(
                    (float)(p.X - origin.X), (float)(p.Y - origin.Y), (float)-(p.Z - origin.Z));
            }
        }

        static int Revision(Body body)
        {
            // vx AND vr are authoritative; same-count replacements must refresh as well.
            int fingerprint = body.Mined.Count;
            foreach (int cell in body.Mined)
                fingerprint = unchecked(fingerprint ^ (cell * 486187739 + 104729));
            return fingerprint;
        }

        static void Release(GameObject root)
        {
            if (!root) return;
            root.SetActive(false);
            foreach (var owner in root.GetComponentsInChildren<OwnedUnityResources>(true))
                owner.ReleaseMeshes();
            OwnedUnityResources.Release(root);
        }

        GameObject Build(Rock rock, bool fine)
        {
            // 04 helper's exposed faces use ALL authoritative occupied cells, never only a chunk's
            // local subset. Its returned meshes are uniquely owned by the corresponding slice.
            // Immutable authoritative index collection; no local mutation or collision proxy.
            var parts = fine
                ? SectorVoxelMeshBuilder.Build(rock.Source.Voxels, rock.Source.Tint,
                    voxelSize, rock.Source.Mined, arena: arena)
                : SectorVoxelMeshBuilder.BuildCoarse(rock.Source.Voxels, rock.Source.Tint,
                    voxelSize, rock.Source.Mined);
            var result = new GameObject(fine ? "Exact source fine surface" : "Source coarse LOD");
            result.SetActive(false);
            result.transform.SetParent(rock.Root.transform, false);
            try
            {
                foreach (var part in parts)
                {
                    var child = new GameObject(part.IsGlow ? "Source ore glow" : "Source asteroid surface");
                    child.transform.SetParent(result.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                    child.AddComponent<MeshRenderer>().sharedMaterial =
                        part.IsGlow ? OriginalArt.Glow : OriginalArt.Lit;
                }
                result.AddComponent<OwnedUnityResources>().CaptureMeshes();
                result.SetActive(true);
                return result;
            }
            catch
            {
                foreach (var part in parts) OwnedUnityResources.Release(part.Mesh);
                OwnedUnityResources.Release(result);
                throw;
            }
        }

        // Invoked after Game.World.Mine mutates its validated source ordinal, never local prediction.
        // Hide stale material immediately; Tick rebuilds exactly one changed body, not the world.
        public void VoxelChanged(int sourceId)
        {
            foreach (var rock in rocks)
            {
                if (rock.Source.SourceId != sourceId) continue;
                Release(rock.Coarse);
                Release(rock.Fine);
                rock.Coarse = rock.Fine = null;
                rock.Revision = rock.FineRevision = -1;
                return;
            }
        }

        public void Tick(V3 cameraPosition)
        {
            if (nextRock < rocks.Count)
            {
                // A single job per render frame makes loading depend on FPS (130 Rim rocks).
                // Keep a bounded batch and a soft CPU/wall budget; an indivisible mesh job may
                // exceed the budget, so this is not a promised frame-time/hardware limit.
                long start = Stopwatch.GetTimestamp();
                int built = 0;
                do
                {
                    var rock = rocks[nextRock];
                    if (arena) rock.Fine = Build(rock, true); // Source buildRocks always draws full fine arena cover.
                    else rock.Coarse = Build(rock, false);
                    rock.Revision = Revision(rock.Source);
                    nextRock++;
                    built++;
                }
                while (nextRock < rocks.Count && built < 8
                    && (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency < .003);
                return;
            }
            if (arena) return; // Static source arena: no mining, no near/far switch.
            // Rebuild invalidated meshless bodies directly at their target LOD (fine near,
            // coarse far) so mining never flashes coarse or disappears for a frame; throttle
            // only background LOD switches where a valid mesh is already visible.
            bool budgetedWork = false;
            foreach (var rock in rocks)
            {
                int revision = Revision(rock.Source);
                double distance = (cameraPosition - rock.Source.Position).Length - rock.Source.Radius;
                int lod = FineDistance;
                bool coarseValid = rock.Coarse && rock.Revision == revision;
                bool fineValid = rock.Fine && rock.FineRevision == revision;
                bool hadVisibleMesh = coarseValid || fineValid;
                if (distance < lod)
                {
                    if (!fineValid && (!hadVisibleMesh || !budgetedWork))
                    {
                        if (rock.Coarse && !coarseValid)
                        {
                            Release(rock.Coarse);
                            rock.Coarse = null;
                            rock.Revision = -1;
                        }
                        var fine = Build(rock, true);
                        Release(rock.Fine);
                        rock.Fine = fine;
                        rock.FineRevision = revision;
                        if (rock.Coarse) rock.Coarse.SetActive(false);
                        if (hadVisibleMesh) budgetedWork = true;
                        continue;
                    }
                }
                else if (!coarseValid && (!hadVisibleMesh || !budgetedWork))
                {
                    if (rock.Fine && !fineValid)
                    {
                        Release(rock.Fine);
                        rock.Fine = null;
                        rock.FineRevision = -1;
                    }
                    var coarse = Build(rock, false);
                    Release(rock.Coarse);
                    rock.Coarse = coarse;
                    rock.Revision = revision;
                    if (rock.Fine) rock.Fine.SetActive(false);
                    if (hadVisibleMesh) budgetedWork = true;
                    continue;
                }
                if (rock.Fine)
                {
                    // Browser caches fine beyond the near range but draws coarse
                    // immediately; discard the private fine mesh only past 1.5x.
                    bool showFine = distance < lod && rock.FineRevision == revision;
                    bool showCoarse = !showFine && coarseValid;
                    rock.Fine.SetActive(showFine || !showCoarse);
                    if (rock.Coarse) rock.Coarse.SetActive(showCoarse);
                    if (distance > lod * 1.5)
                    {
                        if (coarseValid)
                        {
                            Release(rock.Fine);
                            rock.Fine = null;
                            rock.FineRevision = -1;
                        }
                    }
                }
                else if (rock.Coarse)
                {
                    rock.Coarse.SetActive(coarseValid);
                }
            }
        }
    }
}
