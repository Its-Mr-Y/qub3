using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // _world.js buildDockMechanic: cosmetic, one Hub-local actor; never a repair transaction.
    internal sealed class NativeHubDockMechanic : IDisposable
    {
        const int PortCount = 16, SparkCount = 12;
        readonly GameObject owner, bot;
        readonly Transform head, arm, tool, nozzle, arc;
        readonly Transform[] wheels = new Transform[4];
        readonly Transform[,] lids = new Transform[PortCount, 2];
        readonly Vector3[] ports = new Vector3[PortCount];
        readonly Transform[] sparks = new Transform[SparkCount];
        readonly Vector3[] sparkVelocity = new Vector3[SparkCount];
        readonly float[] sparkLife = new float[SparkCount];
        readonly Material[] materials = new Material[5];
        int portIndex = -1, sparkCursor, selectedSpawn = -1;
        float progress, duration = 1, lastOpen, sparkTimer, clock;
        bool returning, disposed;
        object selectedActor;
        GameObject selectedModel;
        string geometry;
        Vector3 approach, stand, localTip;
        Quaternion shipRotation;
        Vector3 tip;

        static float Clamp(float value) => Mathf.Clamp01(value);
        static Material Surface(string hex, float metal, float rough, bool glow = false)
        {
            var m = new Material(glow ? OriginalArt.Glow : OriginalArt.Lit);
            m.color = OriginalArt.ColorOf(hex);
            if (!glow) { m.SetFloat("_Metalness", metal); m.SetFloat("_Roughness", rough); }
            return m;
        }
        static Transform Part(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, PrimitiveType primitive = PrimitiveType.Cube)
        {
            var obj = GameObject.CreatePrimitive(primitive);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = size;
            var collider = obj.GetComponent<Collider>();
            if (collider) { collider.enabled = false; OwnedUnityResources.Release(collider); }
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            return obj.transform;
        }
        public NativeHubDockMechanic(Transform hub)
        {
            owner = new GameObject("Hub dock mechanic (cosmetic)");
            owner.transform.SetParent(hub, false);
            try
            {
                var hull = materials[0] = Surface("#93a9b8", .6f, .5f);
                var dark = materials[1] = Surface("#1c3040", .65f, .55f);
                var gold = materials[2] = Surface("#cba56e", .7f, .35f);
                var light = materials[3] = Surface("#72ecdc", 0, 1, true);
                var window = materials[4] = Surface("#ffd9a0", 0, 1, true);
                for (int i = 0; i < PortCount; i++)
                {
                    float a = i * Mathf.PI / 8;
                    // S.HUB_PARTS gold supports: [604 sin(a),-38,604 cos(a)].
                    ports[i] = new Vector3(604 * Mathf.Sin(a), 0, -604 * Mathf.Cos(a));
                    Part(owner.transform, "Gold deck hatch frame", ports[i] + new Vector3(0, .05f, 0),
                        new Vector3(3.6f, .1f, 3.6f), gold);
                    Part(owner.transform, "Dark deck hatch seam", ports[i] + new Vector3(0, .12f, 0),
                        new Vector3(3.25f, .06f, 3.25f), dark);
                    for (int half = 0; half < 2; half++)
                        lids[i, half] = Part(owner.transform, "Sliding hatch half", Vector3.zero,
                            new Vector3(1.52f, .07f, 3.05f), hull);
                    SlideHatch(i, 0);
                }
                bot = new GameObject("Dock mechanic");
                bot.transform.SetParent(owner.transform, false);
                Part(bot.transform, "Gold chassis", new Vector3(0, .68f, 0), new Vector3(1.12f, .78f, 1), gold);
                Part(bot.transform, "Dark grille", new Vector3(0, .65f, .53f), new Vector3(.74f, .35f, .12f), dark);
                foreach (float x in new[] { -.57f, .57f })
                    foreach (float z in new[] { -.22f, 0, .22f })
                        Part(bot.transform, "Grille vent", new Vector3(x, .83f, -z), new Vector3(.05f, .16f, .07f), dark);
                Part(bot.transform, "Neck", new Vector3(0, 1.13f, -.04f), new Vector3(.36f, .22f, .32f), dark);
                Part(bot.transform, "Antenna", new Vector3(-.37f, 1.23f, .33f), new Vector3(.08f, .67f, .08f), dark);
                Part(bot.transform, "Antenna lamp", new Vector3(-.37f, 1.58f, .33f), new Vector3(.14f, .12f, .14f), window);
                var h = new GameObject("Moving head"); head = h.transform;
                head.SetParent(bot.transform, false); head.localPosition = new Vector3(0, 1.16f, -.04f);
                Part(head, "Head", new Vector3(0, .24f, 0), new Vector3(1.15f, .54f, .58f), hull);
                Part(head, "Face", new Vector3(0, .24f, -.3f), new Vector3(1.04f, .4f, .1f), dark);
                foreach (float side in new[] { -1f, 1f })
                    Part(head, "Eye", new Vector3(side * .29f, .24f, -.37f), new Vector3(.24f, .19f, .08f), light);
                int w = 0;
                foreach (float x in new[] { -.59f, .59f })
                    foreach (float z in new[] { -.38f, .38f })
                    {
                        var wheel = Part(bot.transform, "Wheel", new Vector3(x, .31f, -z),
                            new Vector3(.31f * 2, .24f, .31f * 2), dark, PrimitiveType.Cylinder);
                        wheel.localRotation = Quaternion.Euler(0, 0, 90);
                        Part(wheel, "Hubcap", new Vector3(.1f, -Mathf.Sign(x) * .13f, 0),
                            new Vector3(.13f, .06f, .28f), gold);
                        wheels[w++] = wheel;
                    }
                var aRoot = new GameObject("Welding arm"); arm = aRoot.transform;
                arm.SetParent(bot.transform, false); arm.localPosition = new Vector3(.44f, .83f, -.37f);
                tool = Part(arm, "Extendable tool", new Vector3(0, 0, -.34f), new Vector3(.16f, .16f, .68f), hull);
                Part(arm, "Arm housing", new Vector3(0, 0, -.19f), new Vector3(.29f, .28f, .45f), dark);
                nozzle = Part(arm, "Gold nozzle", new Vector3(0, 0, -.59f), new Vector3(.24f, .24f, .26f), gold);
                arc = Part(arm, "Welding arc", new Vector3(0, 0, -.72f), new Vector3(.16f, .16f, .16f), light);
                for (int i = 0; i < SparkCount; i++)
                {
                    sparks[i] = Part(owner.transform, "Bounded weld spark", Vector3.zero,
                        Vector3.one * .12f, i % 3 == 0 ? window : gold);
                    sparks[i].gameObject.SetActive(false);
                }
                arc.gameObject.SetActive(false); bot.SetActive(false);
            }
            catch { Dispose(); throw; }
        }
        void SlideHatch(int index, float open)
        {
            if (index < 0) return;
            for (int half = 0; half < 2; half++)
                lids[index, half].localPosition = ports[index] + new Vector3(
                    (half == 0 ? -1 : 1) * (.8f + open * 1.45f), .19f, 0);
        }
        void Hide()
        {
            SlideHatch(portIndex, 0); portIndex = -1; lastOpen = 0;
            bot.SetActive(false); arc.gameObject.SetActive(false);
            selectedActor = null; selectedModel = null; geometry = null; selectedSpawn = -1;
            foreach (var spark in sparks) spark.gameObject.SetActive(false);
            Array.Clear(sparkLife, 0, sparkLife.Length);
        }
        bool PickContact(RemoteShip actor, SectorActorVisual visual, FlightState state)
        {
            if (actor.Loadout == null || visual == null || !visual.Model ||
                string.IsNullOrEmpty(visual.GeometryKey) || state.LandingHeight <= 0 ||
                double.IsNaN(state.LandingHeight) || double.IsInfinity(state.LandingHeight)) return false;
            // shipGeo(...).all is in VOX units; use hull.size directly because browser P.mesh.scale is hull.size.
            string hull = (string)actor.Loadout["hull"];
            var hullData = OriginalArt.Catalog["hulls"]?[hull];
            if (hullData == null) return false;
            float size = (float)hullData["size"];
            float scale = (float)SourceDeathParticlePolicy.VoxelSize * size;
            if (scale <= 0 || float.IsNaN(scale) || float.IsInfinity(scale)) return false;
            int stage = actor.Hp < 0 ? 0 : SectorActorVisual.DamageStage(actor.Hp, actor.AppearanceHpMax);
            IReadOnlyList<SourceDeathParticlePolicy.Voxel> voxels;
            try { voxels = NativeDeathParticles.Snapshot(actor.Loadout, stage,
                SectorActorVisual.TeamColor(actor.Team, actor.Team), visual.Capital); }
            catch (Exception) { return false; } // Unsupported source geometry: do not guess.
            if (voxels.Count == 0) return false;
            shipRotation = WorldView.Rotation(state.Rotation);
            float best = float.PositiveInfinity;
            foreach (var voxel in voxels)
            {
                var local = new Vector3((float)voxel.X * scale, (float)voxel.Y * scale, (float)-voxel.Z * scale);
                var rotated = shipRotation * local;
                float lateral = rotated.x * approach.z - rotated.z * approach.x;
                float height = rotated.y + (float)state.LandingHeight - 1.3f;
                float score = lateral * lateral + height * height - 3 * Vector3.Dot(rotated, approach);
                if (score >= best) continue;
                best = score; localTip = local;
            }
            if (float.IsInfinity(best) || float.IsNaN(best)) return false;
            selectedActor = actor; selectedModel = visual.Model; geometry = visual.GeometryKey;
            selectedSpawn = actor.ScopeSpawn;
            return true;
        }
        public bool Visible => !disposed && bot.activeSelf;
        // _world.js frameCamera: follow the hatch above deck level, then frame the mechanic
        // and its contact point together.
        public void FrameCamera(Camera camera)
        {
            float nearHull = Clamp(1 - Vector3.Distance(bot.transform.localPosition, stand) / 5);
            var focus = bot.transform.localPosition;
            focus.y = Mathf.Max(.16f, focus.y) + .95f;
            focus = Vector3.Lerp(focus, tip, nearHull * .42f);
            float span = Mathf.Max(2.7f, nearHull * Vector3.Distance(stand, tip) * .75f);
            float distance = span / (Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2)
                * Mathf.Min(1, camera.aspect));
            var target = owner.transform.TransformPoint(focus);
            var eye = target + bot.transform.rotation * new Vector3(.76f, .46f, .5f) * distance;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        }
        public void Tick(Game game, RemoteShip actor, SectorActorVisual visual, float dt)
        {
            if (disposed) return;
            dt = Mathf.Clamp(dt, 0, .05f); clock += dt;
            var state = game.Predictor.State;
            if (game.Sector != "hub" || !game.IsAdmittedOwnActor(actor)) { Hide(); return; }
            bool continuity = bot.activeSelf && ReferenceEquals(selectedActor, actor)
                && actor != null && actor.ScopeSpawn == selectedSpawn
                && game.Playing && game.Welcomed && !game.Fatal;
            if (!game.WorldPresentationCurrent && !continuity) { Hide(); return; }
            bool docked = game.Docked && (game.WorldPresentationCurrent || continuity) && game.LocalAlive
                && actor != null && game.IsAdmittedOwnActor(actor) && visual != null
                && visual.Model && !visual.Capital && state.Radius > 0;
            var ship = WorldView.Position(state.Position); // Hub root follows floating origin.
            if (docked && (!bot.activeSelf || returning))
            {
                int next = -1; float near = float.PositiveInfinity;
                for (int i = 0; i < PortCount; i++)
                {
                    float dist = Vector2.Distance(new Vector2(ship.x, ship.z), new Vector2(ports[i].x, ports[i].z));
                    if (dist <= state.Radius + 3 || dist >= near) continue;
                    next = i; near = dist;
                }
                if (next < 0) { Hide(); return; }
                if (portIndex != next || !bot.activeSelf) { SlideHatch(portIndex, 0); progress = lastOpen = 0; }
                portIndex = next;
                approach = ports[next] - ship; approach.y = 0;
                if (approach.sqrMagnitude < .0001f) { Hide(); return; }
                approach.Normalize();
                if (!PickContact(actor, visual, state)) { Hide(); return; }
                duration = Mathf.Max(.9f, Vector3.Distance(ports[next], ship) / 38f);
                returning = false; bot.SetActive(true);
            }
            if (!bot.activeSelf) return;
            if (docked)
            {
                if (!ReferenceEquals(selectedActor, actor) || selectedModel != visual.Model || geometry != visual.GeometryKey)
                    if (!PickContact(actor, visual, state)) { Hide(); return; }
                shipRotation = WorldView.Rotation(state.Rotation);
                tip = ship + shipRotation * localTip + approach * (float)(SourceDeathParticlePolicy.VoxelSize * (float)OriginalArt.Catalog["hulls"][(string)actor.Loadout["hull"]]["size"] * .5);
                stand = tip + approach * 1.8f; stand.y = .16f;
            }
            else returning = true;
            progress = Clamp(progress + (returning ? -1 : 1) * dt / (duration + .45f));
            float elapsed = progress * (duration + .45f), travel = Clamp((elapsed - .45f) / duration);
            float distance = Vector3.Distance(ports[portIndex], stand);
            float open = Clamp(elapsed / .18f) * (1 - Clamp(travel * distance / 3 - 1));
            if (open != lastOpen) { SlideHatch(portIndex, open); lastOpen = open; }
            bot.transform.localPosition = Vector3.Lerp(ports[portIndex], stand, travel);
            bot.transform.localPosition = new Vector3(bot.transform.localPosition.x,
                Mathf.Lerp(-2, .18f, Clamp((elapsed - .12f) / .33f)), bot.transform.localPosition.z);
            bot.transform.localRotation = Quaternion.Euler(0, Mathf.Atan2(approach.x, approach.z) * Mathf.Rad2Deg, 0);
            foreach (var wheel in wheels)
                wheel.localRotation = Quaternion.Euler(0, -travel * distance / .31f * Mathf.Rad2Deg, 90);
            bool working = docked && progress >= 1 && Math.Abs(state.Position.Y - state.LandingHeight) < .4;
            arc.gameObject.SetActive(working);
            head.localRotation = Quaternion.Euler(0, 0, working ? .12f * Mathf.Sin(clock * 2.4f) * Mathf.Rad2Deg : 4.01f);
            if (working)
            {
                var armPosition = arm.position;
                float length = Vector3.Distance(armPosition, owner.transform.TransformPoint(tip));
                arm.rotation = Quaternion.LookRotation(armPosition - owner.transform.TransformPoint(tip));
                tool.localScale = new Vector3(.16f, .16f, length);
                tool.localPosition = new Vector3(0, 0, -length / 2);
                nozzle.localPosition = new Vector3(0, 0, -Mathf.Max(.2f, length - .18f));
                arc.localPosition = new Vector3(0, 0, -length);
                arc.localScale = Vector3.one * (.15f + .13f * Mathf.Abs(Mathf.Sin(clock * 19)));
                sparkTimer -= dt;
                if (sparkTimer <= 0)
                {
                    sparkTimer = .16f;
                    for (int i = 0; i < 3; i++)
                    {
                        int index = sparkCursor++ % SparkCount;
                        sparks[index].gameObject.SetActive(true);
                        sparks[index].localPosition = tip;
                        sparkVelocity[index] = approach * UnityEngine.Random.Range(1f, 3f)
                            + new Vector3(UnityEngine.Random.Range(-1.6f, 1.6f),
                                UnityEngine.Random.Range(1f, 3f), UnityEngine.Random.Range(-1.6f, 1.6f));
                        sparkLife[index] = .34f;
                    }
                }
            }
            else
            {
                arm.localRotation = Quaternion.Euler(-.6f * Mathf.Rad2Deg, 0, 0);
                nozzle.localPosition = new Vector3(0, 0, -.59f);
                tool.localPosition = new Vector3(0, 0, -.34f);
                tool.localScale = new Vector3(.16f, .16f, .68f);
            }
            for (int i = 0; i < SparkCount; i++)
                if (sparkLife[i] > 0)
                {
                    sparkLife[i] -= dt;
                    sparks[i].localPosition += sparkVelocity[i] * dt;
                    if (sparkLife[i] <= 0) sparks[i].gameObject.SetActive(false);
                }
            if (returning && progress <= 0) Hide();
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (owner) { owner.SetActive(false); OwnedUnityResources.Release(owner); }
            foreach (var material in materials) if (material) OwnedUnityResources.Release(material);
        }
    }
}
