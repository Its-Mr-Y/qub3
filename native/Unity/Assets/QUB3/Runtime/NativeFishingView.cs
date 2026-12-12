using System;
using System.Collections.Generic;
using Qub3.Native;
using Qub3.Native.ProposedFishing;
using Qub3.Native.ProposedFishingRope;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Source-routed fishing presentation; owns only Unity geometry, never authoritative outcomes.
    // NativeApp calls after WorldView.Draw with its pre-Pump unrounded frame clock.
    public sealed class NativeFishingView : MonoBehaviour
    {
        sealed class Visual : IDisposable
        {
            public NativeFishingState.Line Line;
            public GameObject Group, Mount, Drum, Bob;
            public Mesh Route;
            public MeshFilter RouteFilter;
            public MeshRenderer RouteRenderer;
            public ProposedFishingRopeState Router = new ProposedFishingRopeState();
            public ProposedHookedCreatureView Creature;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            public readonly FishingDrawSubmissionReceipt Receipt = new FishingDrawSubmissionReceipt();
#endif
            public void Dispose()
            {
                Creature?.Dispose(); Creature = null;
                if (Group) { Group.SetActive(false); UnityEngine.Object.Destroy(Group); }
                if (Route) UnityEngine.Object.Destroy(Route);
                Group = Mount = Drum = Bob = null; Route = null;
            }
        }
        readonly Dictionary<int, Visual> active = new Dictionary<int, Visual>();
        readonly Matrix4x4[] matrices = new Matrix4x4[768];
        Mesh chain, hookMesh, tipMesh, drumMesh;
        Material chainMaterial, lineMaterial, housingMaterial, glowMaterial;
        Game owner;
        World world;
        int generation, mid, spawn;
        long epoch;
        WorldView view;
        // Owned by THIS view, never a static Game/world cache.
        readonly NativeFishingSceneCache sceneCache = new NativeFishingSceneCache();
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        readonly FishingDrawRefusalReceipt ownRefusal = new FishingDrawRefusalReceipt();
        // Only populated by the already performed TryFrame (no additional world scan).
        FishingSceneRefusal ownSceneRefusal;
        WorldRockFailure ownWorldFailure;
        FishingShipCaptureRefusal ownShipFailure;
        int ownFailedShipId = -1;
#endif

        static Color Color(int hex) => new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
        static Material Material(string shaderName, int hex, bool instancing = false)
        {
            var shader = Shader.Find(shaderName);
            if (!shader || !shader.isSupported)
                throw new InvalidOperationException("Required fishing shader unavailable: " + shaderName);
            return new Material(shader) { color = Color(hex), enableInstancing = instancing };
        }
        static GameObject Part(string name, PrimitiveType primitive, Transform parent, Material material)
        {
            var part = GameObject.CreatePrimitive(primitive);
            part.name = name; part.transform.SetParent(parent, false);
            var collider = part.GetComponent<Collider>(); if (collider) Destroy(collider);
            var renderer = part.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; // original Three meshes default castShadow=false
            renderer.receiveShadows = false;
            return part;
        }
        static GameObject Gear(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return part;
        }
        void EnsureResources()
        {
            if (chain) return;
            hookMesh = FishingGearGeometry.Hook();
            tipMesh = FishingGearGeometry.Tip();
            drumMesh = FishingGearGeometry.Drum();
            var c = KnownRopePresentation.BuildChainMesh();
            chain = new Mesh { name = "Original fishing chain links" };
            var positions = new Vector3[c.Positions.Length / 3];
            var normals = new Vector3[positions.Length];
            var uv = new Vector2[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = new Vector3(c.Positions[i * 3], c.Positions[i * 3 + 1], -c.Positions[i * 3 + 2]);
                normals[i] = new Vector3(c.Normals[i * 3], c.Normals[i * 3 + 1], -c.Normals[i * 3 + 2]);
                uv[i] = new Vector2(c.UV[i * 2], c.UV[i * 2 + 1]);
            }
            var indices = (int[])c.Indices.Clone();
            for (int i = 0; i < indices.Length; i += 3) { int swap = indices[i + 1]; indices[i + 1] = indices[i + 2]; indices[i + 2] = swap; }
            chain.vertices = positions; chain.normals = normals; chain.uv = uv; chain.triangles = indices;
            chainMaterial = Material("QUB3/FishingLit", KnownRopePresentation.ChainColor, true);
            chainMaterial.SetFloat("_Standard", 1);
            chainMaterial.SetFloat("_Metalness", (float)KnownRopePresentation.ChainMetalness);
            chainMaterial.SetFloat("_Roughness", (float)KnownRopePresentation.ChainRoughness);
            lineMaterial = Material("QUB3/FishingLine", KnownRopePresentation.LineColor);
            lineMaterial.color = new Color(lineMaterial.color.r, lineMaterial.color.g,
                lineMaterial.color.b, (float)KnownRopePresentation.LineOpacity);
            housingMaterial = Material("QUB3/FishingLit", KnownRopePresentation.WinchColor);
            glowMaterial = Material("QUB3/FishingBasic", KnownRopePresentation.HookLightColor);
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Only current accepted line+actor and the same drawn frame can attest a draw path.
        // Near: after Graphics.DrawMeshInstanced returned; far: live enabled renderer + >=2 vertices.
        // Neither path proves any pixels were rendered or approved by a human.
        public FishingDrawSubmissionSnapshot OwnRopeReceiptForSmoke(Game game)
        {
            int frame = Time.frameCount;
            if (game == null || !game.FishingScopeCurrent() || !ReferenceEquals(owner, game)
                || !ReferenceEquals(world, game.World) || generation != game.Generation
                || mid != game.MatchMid || epoch != game.WorldEpoch || spawn != game.Predictor.Spawn
                || !game.LocalAlive || !game.Ships.TryGetValue(game.You, out var actor)
                || actor.Hidden || !active.TryGetValue(game.You, out var visual)
                || !visual.Group || !visual.Group.activeInHierarchy || !ReferenceEquals(visual.Line.Owner, actor)
                || !ReferenceEquals(game.Fishing.LocalLine(game.You), visual.Line))
                return new FishingDrawSubmissionSnapshot(frame, 0, 0);
            var receipt = visual.Receipt.Read(frame, actor, visual.Line);
            // Distant mesh must still be enabled now; a stale desired line state cannot attest draw.
            if (!visual.RouteRenderer || !visual.RouteRenderer.enabled)
                return new FishingDrawSubmissionSnapshot(frame, receipt.NearSubmittedLinks, 0);
            return receipt;
        }
#endif
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Only diagnostic: a current own line and the SAME guard as the draw receipt
        // are required. None also means no current attempt; it does NOT imply draw.
        public FishingDrawRefusal OwnRopeRefusalForSmoke(Game game)
        {
            if (game == null || !game.FishingScopeCurrent() || !ReferenceEquals(owner, game)
                || !ReferenceEquals(world, game.World) || generation != game.Generation
                || mid != game.MatchMid || epoch != game.WorldEpoch || spawn != game.Predictor.Spawn
                || !game.LocalAlive || !game.Ships.TryGetValue(game.You, out var actor)
                || actor.Hidden || game.Fishing.LocalLine(game.You) is not NativeFishingState.Line line
                || !ReferenceEquals(line.Owner, actor)) return FishingDrawRefusal.None;
            return ownRefusal.Read(Time.frameCount, actor, line);
        }
        public FishingSceneRefusal OwnSceneRefusalForSmoke(Game game)
            => OwnRopeRefusalForSmoke(game) == FishingDrawRefusal.SceneCaptureRejected
                ? ownSceneRefusal : FishingSceneRefusal.None;
        public WorldRockFailure OwnWorldRefusalForSmoke(Game game)
            => OwnRopeRefusalForSmoke(game) == FishingDrawRefusal.SceneCaptureRejected
                ? ownWorldFailure : WorldRockFailure.None;
        public FishingShipCaptureRefusal OwnShipRefusalForSmoke(Game game)
            => OwnRopeRefusalForSmoke(game) == FishingDrawRefusal.SceneCaptureRejected
                ? ownShipFailure : FishingShipCaptureRefusal.None;
        public int OwnFailedShipIdForSmoke(Game game)
            => OwnRopeRefusalForSmoke(game) == FishingDrawRefusal.SceneCaptureRejected
                ? ownFailedShipId : -1;
#endif
        Visual Create(NativeFishingState.Line line)
        {
            var f = new Visual { Line = line };
            try
            {
                f.Group = new GameObject("Fishing line " + line.ShipId);
                f.Group.transform.SetParent(transform, false);
                f.Route = new Mesh { name = "Fishing route " + line.ShipId, indexFormat = IndexFormat.UInt16 };
                var linePart = new GameObject("Source routed distant line");
                linePart.transform.SetParent(f.Group.transform, false);
                f.RouteFilter = linePart.AddComponent<MeshFilter>(); f.RouteFilter.sharedMesh = f.Route;
                f.RouteRenderer = linePart.AddComponent<MeshRenderer>(); f.RouteRenderer.sharedMaterial = lineMaterial;
                f.RouteRenderer.shadowCastingMode = ShadowCastingMode.Off;
                f.RouteRenderer.receiveShadows = false;
                f.Mount = new GameObject("Belly winch mount");
                f.Mount.transform.SetParent(f.Group.transform, false);
                var housing = Part("Winch housing", PrimitiveType.Cube, f.Mount.transform, housingMaterial);
                housing.transform.localScale = new Vector3(1.4f, .55f, 1.1f);
                f.Drum = Gear("Original winch drum", drumMesh, f.Mount.transform, chainMaterial);
                f.Drum.transform.localPosition = new Vector3(0, -.35f, 0);
                f.Bob = new GameObject("Hook"); f.Bob.transform.SetParent(f.Group.transform, false);
                Gear("Original Catmull-Rom hook", hookMesh, f.Bob.transform, chainMaterial);
                var tip = Gear("Original hook cone", tipMesh, f.Bob.transform, chainMaterial);
                tip.transform.localPosition = new Vector3(.83f, -.13f, 0);
                tip.transform.localRotation = WorldView.Rotation(Q4.EulerXYZ(new V3(0, 0, KnownRopePresentation.TipZ)));
                var light = Part("Hook light", PrimitiveType.Cube, f.Bob.transform, glowMaterial);
                light.transform.localPosition = new Vector3(0, .45f, 0);
                light.transform.localScale = new Vector3(.3f, .25f, .3f);
                // CreatureArt is a real resource-backed original voxel model; its pose is reflected once.
                f.Creature = new ProposedHookedCreatureView(f.Group.transform,
                    () => f.Group && active.TryGetValue(line.ShipId, out var current) && ReferenceEquals(current, f)
                        && ReferenceEquals(current.Line, line) && owner != null && owner.FishingScopeCurrent());
                return f;
            }
            catch { f.Dispose(); throw; }
        }
        void ClearVisuals()
        {
            foreach (var item in active.Values) item.Dispose();
            active.Clear();
        }
        void Clear()
        {
            ClearVisuals(); sceneCache.Retire(); owner = null; world = null;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            ownRefusal.Retire(); ownSceneRefusal = FishingSceneRefusal.None;
            ownWorldFailure = WorldRockFailure.None;
            ownShipFailure = FishingShipCaptureRefusal.None; ownFailedShipId = -1;
#endif
        }
        void OnDestroy()
        {
            Clear();
            foreach (var material in new[] { chainMaterial, lineMaterial, housingMaterial, glowMaterial })
                if (material) Destroy(material);
            if (chain) Destroy(chain);
            if (hookMesh) Destroy(hookMesh);
            if (tipMesh) Destroy(tipMesh);
            if (drumMesh) Destroy(drumMesh);
        }
        static Matrix4x4 ReflectedMatrix(float[] src, int offset, WorldView v)
        {
            // Three source matrices are column-major Float32. H M H, H=diag(1,1,-1).
            var m = Matrix4x4.identity;
            m.m00 = src[offset]; m.m01 = src[offset + 4]; m.m02 = -src[offset + 8];
            m.m10 = src[offset + 1]; m.m11 = src[offset + 5]; m.m12 = -src[offset + 9];
            m.m20 = -src[offset + 2]; m.m21 = -src[offset + 6]; m.m22 = src[offset + 10];
            m.m03 = src[offset + 12] - (float)v.OriginX;
            m.m13 = src[offset + 13] - (float)v.OriginY;
            m.m23 = -src[offset + 14] + (float)v.OriginZ;
            return m;
        }
        static void DrawRoute(Visual visual, RopeState state, WorldView view)
        {
            visual.Group.SetActive(state.GroupVisible);
            if (!state.GroupVisible) return;
            int count = state.DrawCount;
            if (count < 2) return;
            var vertices = new Vector3[count]; var indices = new int[(count - 1) * 2];
            for (int i = 0; i < count; i++)
            {
                vertices[i] = new Vector3(state.LinePositions[i * 3], state.LinePositions[i * 3 + 1], -state.LinePositions[i * 3 + 2]);
                if (i > 0) { indices[(i - 1) * 2] = i - 1; indices[(i - 1) * 2 + 1] = i; }
            }
            visual.Route.Clear(); visual.Route.vertices = vertices;
            visual.Route.SetIndices(indices, MeshTopology.Lines, 0);
            visual.Route.RecalculateBounds();
            visual.RouteRenderer.enabled = state.LineVisible;
            // Local origin is view.Relative(0); route vertices remain source-space Float32.
        }
        public void Draw(Game game, WorldView presentation, V3 visualPosition, double frameSeconds)
        {
            view = presentation;
            if (game == null || view == null || !view.VisualReady || !game.FishingScopeCurrent()) { Clear(); return; }
            // Original fishLines skips every ship with no fl. Do not scan/index the
            // entire sector merely because fishing is an inherited host capability.
            if (!game.Fishing.HasLines) { Clear(); return; }
            if (!ReferenceEquals(owner, game) || !ReferenceEquals(world, game.World)
                || generation != game.Generation || mid != game.MatchMid
                || epoch != game.WorldEpoch || spawn != game.Predictor.Spawn)
            {
                Clear(); owner = game; world = game.World; generation = game.Generation;
                mid = game.MatchMid; epoch = game.WorldEpoch; spawn = game.Predictor.Spawn;
            }
            // Warm resources have no Unity creation/callback between TryFrame's final
            // FULL publication scan and the first line. A newly created mesh/material
            // may call external Unity code, so that first line still scans again.
            // Every later line rescans AFTER the preceding rope/creature callbacks.
            bool resourcesReady = chain;
            // Browser frame(): Math.min(.05, raw / 1000) || .016, including a zero frame.
            double dt = Math.Min(.05, Time.unscaledDeltaTime);
            if (dt == 0) dt = .016;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            var ownLine = game.Fishing.LocalLine(game.You);
            if (ownLine != null && game.Ships.TryGetValue(game.You, out var ownActor)
                && ReferenceEquals(ownLine.Owner, ownActor))
                ownRefusal.Begin(Time.frameCount, ownActor, ownLine);
            else ownRefusal.Retire();
            ownSceneRefusal = FishingSceneRefusal.None; ownWorldFailure = WorldRockFailure.None;
            ownShipFailure = FishingShipCaptureRefusal.None; ownFailedShipId = -1;
#endif
            if (!sceneCache.TryFrame(game, frameSeconds, out var capture, out var rocks, out var sceneShips))
            {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                ownSceneRefusal = sceneCache.LastRefusal; ownWorldFailure = sceneCache.LastWorldFailure;
                ownShipFailure = sceneCache.LastShipFailure; ownFailedShipId = sceneCache.LastFailedShipId;
                ownRefusal.Record(Time.frameCount, FishingDrawRefusal.SceneCaptureRejected);
#endif
                ClearVisuals(); return;
            }
            if (!resourcesReady) EnsureResources();
            var seen = new HashSet<int>();
            bool firstLine = true;
            foreach (var line in game.Fishing.Lines)
            {
                if (!game.FishingScopeCurrent()) { Clear(); return; }
                if ((!firstLine || !resourcesReady) && !capture.TryGetRocks(out rocks, out _))
                {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    ownRefusal.Record(Time.frameCount, FishingDrawRefusal.SceneRocksRetired);
#endif
                    // Preserve the original gameplay/cache teardown. Clear retires this
                    // diagnostic too; None afterwards is unknown, never draw acceptance.
                    Clear(); return;
                }
                firstLine = false;
                int id = line.ShipId;
                if (!game.Ships.TryGetValue(id, out var actor) || !ReferenceEquals(actor, line.Owner))
                {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    if (id == game.You) ownRefusal.Record(Time.frameCount, FishingDrawRefusal.OwnActorOrLineChanged);
#endif
                    continue;
                }
                bool mine = id == game.You;
                RemoteSample pose = null;
                if (!mine && !game.TryRemotePose(id, frameSeconds, out pose)) continue;
                // Remote pose MUST use the same unrounded pre-Pump frame time as WorldView.
                var phase = mine ? game.Fishing.Phase.Snapshot : null;
                var frame = new RopeFrame
                {
                    Alive = mine ? game.LocalAlive : pose.Alive, Hidden = !mine && actor.Hidden,
                    IsLocal = mine, LocalVPosition = visualPosition,
                    LocalVRotation = game.Predictor.State.Rotation,
                    Position = mine ? visualPosition : pose.P,
                    Rotation = mine ? game.Predictor.State.Rotation : pose.Q,
                    Camera = new V3(view.FlightCamera.transform.position.x + view.OriginX,
                        view.FlightCamera.transform.position.y + view.OriginY,
                        -view.FlightCamera.transform.position.z + view.OriginZ),
                    Hull = actor.Hull, Skin = (string)actor.Loadout?["skin"],
                    Winch = (string)actor.Mount?["winch"],
                    LocalPhase = phase?.Phase == Qub3.Native.FishingPolicy.FishingPhase.Reel ? "reel"
                        : phase?.Phase == Qub3.Native.FishingPolicy.FishingPhase.Retrieve ? "retrieve" : null,
                    Dt = dt,
                };
                if (!active.TryGetValue(id, out var visual) || !ReferenceEquals(visual.Line, line))
                {
                    if (visual != null) { visual.Dispose(); active.Remove(id); }
                    visual = Create(line); active[id] = visual;
                }
                seen.Add(id);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                visual.Receipt.Begin(Time.frameCount, actor, line);
#endif
                var plan = KnownRopePresentation.Prepare(line.Rope, frame);
                if (plan == null)
                {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    if (mine) ownRefusal.Record(Time.frameCount, FishingDrawRefusal.OwnRopeRemoved);
#endif
                    visual.Dispose(); active.Remove(id); continue;
                }
                var scene = new ProposedFishingCollisionScene(rocks, sceneShips, actor);
                var moved = scene.Move(plan.PreviousBob, plan.DesiredBob, false, 1.6);
                var prefix = KnownRopePresentation.AcceptMovedBob(line.Rope, plan, moved);
                // Source fishLines invokes fishCreatureTick after fishMove, before local routing/visibility.
                visual.Creature.TickKnown(new HookedCreatureKnownFrame(mine,
                    phase?.Phase == Qub3.Native.FishingPolicy.FishingPhase.Reel
                        ? HookedCreaturePhase.Reel : HookedCreaturePhase.Other,
                    phase?.Id, phase?.Pull.HasValue == true ? CreaturePull.FromNumber(phase.Pull.Value) : CreaturePull.Absent,
                    moved), dt);
                if (prefix != null) visual.Router.Route = new List<V3>(prefix);
                var route = ProposedFishingRopeRouter.Update(visual.Router, plan.Anchor, moved, scene, 400);
                KnownRopePresentation.ApplyKnownRoute(line.Rope, plan, route);
                visual.Group.transform.position = view.Relative(new V3());
                visual.Mount.transform.localPosition = WorldView.Position(plan.Anchor);
                visual.Mount.transform.localRotation = WorldView.Rotation(plan.Rotation);
                visual.Bob.transform.localPosition = WorldView.Position(line.Rope.BobPosition);
                visual.Bob.transform.localRotation = WorldView.Rotation(line.Rope.BobRotation);
                visual.Drum.transform.localRotation = WorldView.Rotation(
                    Q4.EulerXYZ(new V3(line.Rope.DrumX, 0, Math.PI / 2)));
                DrawRoute(visual, line.Rope, view);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                visual.Receipt.AfterFarRendererUpdate(Time.frameCount,
                    visual.Group.activeInHierarchy && visual.RouteRenderer.enabled && line.Rope.LineVisible,
                    visual.Route.vertexCount);
                if (mine) ownRefusal.Record(Time.frameCount, route == null
                    ? FishingDrawRefusal.RouteBlocked : !line.Rope.GroupVisible
                    ? FishingDrawRefusal.GroupHidden : FishingDrawRefusal.NoDrawableGeometry);
#endif
                if (route != null && line.Rope.GroupVisible && line.Rope.LinksVisible)
                {
                    for (int i = 0; i < line.Rope.LinkCount; i++)
                        matrices[i] = ReflectedMatrix(line.Rope.LinkMatrices, i * 16, view);
                    Graphics.DrawMeshInstanced(chain, 0, chainMaterial, matrices, line.Rope.LinkCount,
                        null, ShadowCastingMode.Off, false, 0, view.FlightCamera);
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                    visual.Receipt.AfterNearSubmission(Time.frameCount, line.Rope.LinkCount);
#endif
                }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                if (mine && visual.Receipt.Read(Time.frameCount, actor, line).HasCurrentSubmission)
                    ownRefusal.Record(Time.frameCount, FishingDrawRefusal.None); // ONLY the guarded AFTER-call receipt proves submission.
#endif
            }
            var retired = new List<int>();
            foreach (var pair in active) if (!seen.Contains(pair.Key)) { pair.Value.Dispose(); retired.Add(pair.Key); }
            foreach (var id in retired) active.Remove(id);
        }
    }
}
