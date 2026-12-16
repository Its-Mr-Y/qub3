using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Cosmetic Hub repair droid: emerges from a recessed deck hatch on whichever orbiting
    // Hub docking disc the pilot lands on, rolls up beside the hull, scans with a holo-pad,
    // and welds with live plasma-arc sparks and dynamic illumination.
    internal sealed class NativeHubDockMechanic : IDisposable
    {
        const int SparkCount = 24;
        readonly GameObject owner, hatchRoot, bot;
        readonly Transform head, arm, tool, nozzle, arc, scannerArm, holoPad, scanBeam, antennaLamp, visorSweep;
        readonly Transform[] eyes = new Transform[2];
        readonly Transform[] wheels = new Transform[4];
        readonly Transform[] lids = new Transform[2];
        readonly Transform[] sparks = new Transform[SparkCount];
        readonly Vector3[] sparkVelocity = new Vector3[SparkCount];
        readonly float[] sparkLife = new float[SparkCount];
        readonly Material[] materials = new Material[7];
        readonly Light weldLight;

        int activeDisc = -1, sparkCursor, selectedSpawn = -1;
        float progress, duration = 1f, lastOpen, sparkTimer, clock;
        bool returning, disposed;
        object selectedActor;
        GameObject selectedModel;
        string geometry;
        Vector3 hatchDiscOffset, approach, standLocal, localTip, tipWorldLocal;
        Quaternion shipRotation;

        static float Clamp(float value) => Mathf.Clamp01(value);

        static Material Surface(string hex, float metal, float rough, bool glow = false)
        {
            var m = new Material(glow ? OriginalArt.Glow : OriginalArt.Lit);
            m.color = OriginalArt.ColorOf(hex);
            if (!glow)
            {
                m.SetFloat("_Standard", 1f);
                m.SetFloat("_Metalness", metal);
                m.SetFloat("_Roughness", rough);
                m.SetFloat("_GrainScale", 0f);
            }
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
                var titanium = materials[0] = Surface("#5a7188", 0.72f, 0.28f);
                var gunmetal = materials[1] = Surface("#16212e", 0.70f, 0.42f);
                var gold     = materials[2] = Surface("#e4a948", 0.78f, 0.26f);
                var cyanGlow = materials[3] = Surface("#42f5ff", 0f, 1f, true);
                var amberGlow= materials[4] = Surface("#ffd378", 0f, 1f, true);
                var whiteArc = materials[5] = Surface("#e6ffff", 0f, 1f, true);
                var visorGlass = materials[6] = Surface("#0b131e", 0.88f, 0.14f);

                // Recessed service bay hatch mounted dynamically onto the active orbiting docking disc
                hatchRoot = new GameObject("Dock mechanic bay hatch");
                hatchRoot.transform.SetParent(owner.transform, false);
                Part(hatchRoot.transform, "Hatch outer bezel", new Vector3(0f, 0.08f, 0f), new Vector3(4.0f, 0.14f, 4.0f), gold);
                Part(hatchRoot.transform, "Hatch recess well", new Vector3(0f, 0.14f, 0f), new Vector3(3.45f, 0.06f, 3.45f), gunmetal);
                // Glowing cyan perimeter strips along the service bay
                Part(hatchRoot.transform, "Bay glow N", new Vector3(0f, 0.16f, 1.88f), new Vector3(3.6f, 0.05f, 0.10f), cyanGlow);
                Part(hatchRoot.transform, "Bay glow S", new Vector3(0f, 0.16f, -1.88f), new Vector3(3.6f, 0.05f, 0.10f), cyanGlow);
                for (int half = 0; half < 2; half++)
                {
                    lids[half] = Part(hatchRoot.transform, "Sliding hatch door", Vector3.zero,
                        new Vector3(1.66f, 0.08f, 3.30f), titanium);
                    Part(lids[half], "Hatch hazard stripe", new Vector3(half == 0 ? 0.36f : -0.36f, 0.52f, 0f),
                        new Vector3(0.14f, 0.12f, 0.92f), gold);
                }
                SlideHatch(0f);
                hatchRoot.SetActive(false);

                // Upgraded articulated industrial-cyberpunk repair droid
                bot = new GameObject("Dock mechanic");
                bot.transform.SetParent(owner.transform, false);

                // Lower chassis bed + glowing cyan underglow + suspension struts
                Part(bot.transform, "Rover underframe", new Vector3(0f, 0.42f, 0f), new Vector3(1.18f, 0.22f, 1.24f), gunmetal);
                Part(bot.transform, "Underglow strip", new Vector3(0f, 0.30f, 0f), new Vector3(0.96f, 0.04f, 1.06f), cyanGlow);
                // Main armored gold/titanium torso with beveled shoulder pauldrons & rear reactor pack
                Part(bot.transform, "Gold main chassis", new Vector3(0f, 0.78f, 0f), new Vector3(1.22f, 0.74f, 1.08f), gold);
                Part(bot.transform, "Titanium chest plate", new Vector3(0f, 0.80f, -0.52f), new Vector3(0.96f, 0.56f, 0.12f), titanium);
                Part(bot.transform, "Chest core LED", new Vector3(0f, 0.82f, -0.59f), new Vector3(0.42f, 0.14f, 0.04f), cyanGlow);
                Part(bot.transform, "Rear power pack", new Vector3(0f, 0.78f, 0.58f), new Vector3(0.84f, 0.54f, 0.24f), gunmetal);
                Part(bot.transform, "Rear coolant cell", new Vector3(0f, 0.78f, 0.71f), new Vector3(0.48f, 0.24f, 0.06f), amberGlow);
                foreach (float side in new[] { -1f, 1f })
                {
                    Part(bot.transform, "Shoulder pauldron", new Vector3(side * 0.68f, 0.98f, 0f), new Vector3(0.24f, 0.32f, 0.88f), titanium);
                    Part(bot.transform, "Fender guard", new Vector3(side * 0.70f, 0.54f, 0f), new Vector3(0.22f, 0.10f, 1.34f), gunmetal);
                    foreach (float z in new[] { -0.26f, 0f, 0.26f })
                        Part(bot.transform, "Side intake vent", new Vector3(side * 0.62f, 0.78f, z), new Vector3(0.06f, 0.18f, 0.09f), gunmetal);
                }

                // Articulated neck + tall comms antenna with pulsing amber beacon
                Part(bot.transform, "Neck piston", new Vector3(0f, 1.20f, -0.04f), new Vector3(0.38f, 0.26f, 0.34f), gunmetal, PrimitiveType.Cylinder);
                Part(bot.transform, "Comms mast", new Vector3(-0.44f, 1.48f, 0.36f), new Vector3(0.07f, 0.82f, 0.07f), gunmetal);
                antennaLamp = Part(bot.transform, "Antenna beacon", new Vector3(-0.44f, 1.92f, 0.36f), new Vector3(0.16f, 0.16f, 0.16f), amberGlow, PrimitiveType.Sphere);

                // Expressive armored head with glossy dark visor, twin cyan optic eyes & scanning visor bar
                var h = new GameObject("Moving head");
                head = h.transform;
                head.SetParent(bot.transform, false);
                head.localPosition = new Vector3(0f, 1.24f, -0.04f);
                Part(head, "Head dome", new Vector3(0f, 0.28f, 0f), new Vector3(1.24f, 0.58f, 0.66f), titanium);
                Part(head, "Head crown trim", new Vector3(0f, 0.59f, 0f), new Vector3(0.86f, 0.09f, 0.52f), gold);
                Part(head, "Visor housing", new Vector3(0f, 0.28f, -0.32f), new Vector3(1.12f, 0.40f, 0.12f), visorGlass);
                for (int e = 0; e < 2; e++)
                {
                    float side = e == 0 ? -1f : 1f;
                    eyes[e] = Part(head, "Optic eye", new Vector3(side * 0.29f, 0.28f, -0.39f), new Vector3(0.24f, 0.18f, 0.06f), cyanGlow);
                    Part(head, "Ear sensor", new Vector3(side * 0.66f, 0.28f, 0f), new Vector3(0.12f, 0.28f, 0.28f), gold, PrimitiveType.Cylinder);
                }
                visorSweep = Part(head, "Visor scan bar", new Vector3(0f, 0.14f, -0.39f), new Vector3(0.18f, 0.04f, 0.04f), amberGlow);

                // 4 heavy-duty rover wheels with gold hubcaps
                int w = 0;
                foreach (float x in new[] { -0.68f, 0.68f })
                    foreach (float z in new[] { -0.44f, 0.44f })
                    {
                        var wheel = Part(bot.transform, "Wheel", new Vector3(x, 0.34f, -z),
                            new Vector3(0.68f, 0.26f, 0.68f), gunmetal, PrimitiveType.Cylinder);
                        wheel.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        Part(wheel, "Gold hubcap", new Vector3(0f, -Mathf.Sign(x) * 0.52f, 0f),
                            new Vector3(0.46f, 0.14f, 0.46f), gold, PrimitiveType.Cylinder);
                        wheels[w++] = wheel;
                    }

                // Right arm: telescoping plasma welder + dynamic weld flash light
                var aRoot = new GameObject("Welding arm");
                arm = aRoot.transform;
                arm.SetParent(bot.transform, false);
                arm.localPosition = new Vector3(0.56f, 0.86f, -0.42f);
                Part(arm, "Arm shoulder joint", Vector3.zero, new Vector3(0.28f, 0.28f, 0.28f), gold, PrimitiveType.Sphere);
                Part(arm, "Arm housing", new Vector3(0f, 0f, -0.22f), new Vector3(0.30f, 0.28f, 0.48f), gunmetal);
                tool = Part(arm, "Extendable plasma barrel", new Vector3(0f, 0f, -0.36f), new Vector3(0.15f, 0.15f, 0.72f), titanium);
                nozzle = Part(arm, "Gold plasma nozzle", new Vector3(0f, 0f, -0.64f), new Vector3(0.24f, 0.24f, 0.28f), gold);
                arc = Part(arm, "Welding plasma arc", new Vector3(0f, 0f, -0.78f), new Vector3(0.20f, 0.20f, 0.20f), whiteArc, PrimitiveType.Sphere);
                var lightObj = new GameObject("Weld flash light");
                lightObj.transform.SetParent(arc, false);
                weldLight = lightObj.AddComponent<Light>();
                weldLight.type = LightType.Point;
                weldLight.color = OriginalArt.ColorOf("#88f4ff");
                weldLight.range = 14f;
                weldLight.intensity = 0f;
                weldLight.enabled = false;

                // Left arm: articulated holographic diagnostic scanner
                var sRoot = new GameObject("Scanner arm");
                scannerArm = sRoot.transform;
                scannerArm.SetParent(bot.transform, false);
                scannerArm.localPosition = new Vector3(-0.56f, 0.86f, -0.42f);
                Part(scannerArm, "Scanner joint", Vector3.zero, new Vector3(0.26f, 0.26f, 0.26f), gold, PrimitiveType.Sphere);
                Part(scannerArm, "Scanner strut", new Vector3(0f, 0f, -0.32f), new Vector3(0.16f, 0.16f, 0.64f), gunmetal);
                holoPad = Part(scannerArm, "Holo emitter", new Vector3(0f, 0f, -0.66f), new Vector3(0.26f, 0.18f, 0.18f), titanium);
                scanBeam = Part(scannerArm, "Diagnostic holo beam", new Vector3(0f, 0f, -1.25f), new Vector3(0.42f, 0.05f, 1.05f), cyanGlow);
                scanBeam.gameObject.SetActive(false);

                // 24 bright plasma-weld sparks
                for (int i = 0; i < SparkCount; i++)
                {
                    sparks[i] = Part(owner.transform, "Weld spark", Vector3.zero,
                        new Vector3(0.10f, 0.10f, 0.24f),
                        i % 4 == 0 ? whiteArc : (i % 2 == 0 ? amberGlow : cyanGlow));
                    sparks[i].gameObject.SetActive(false);
                }

                arc.gameObject.SetActive(false);
                bot.SetActive(false);
            }
            catch { Dispose(); throw; }
        }

        void SlideHatch(float open)
        {
            for (int half = 0; half < 2; half++)
                lids[half].localPosition = new Vector3((half == 0 ? -1f : 1f) * (0.84f + open * 1.55f), 0.18f, 0f);
        }

        void Hide()
        {
            SlideHatch(0f);
            activeDisc = -1;
            lastOpen = 0f;
            if (hatchRoot) hatchRoot.SetActive(false);
            if (bot) bot.SetActive(false);
            if (arc) arc.gameObject.SetActive(false);
            if (scanBeam) scanBeam.gameObject.SetActive(false);
            if (weldLight) weldLight.enabled = false;
            selectedActor = null;
            selectedModel = null;
            geometry = null;
            selectedSpawn = -1;
            foreach (var spark in sparks) if (spark) spark.gameObject.SetActive(false);
            Array.Clear(sparkLife, 0, sparkLife.Length);
        }

        bool PickContact(RemoteShip actor, SectorActorVisual visual, FlightState state)
        {
            if (actor.Loadout == null || visual == null || !visual.Model ||
                string.IsNullOrEmpty(visual.GeometryKey) || state.LandingHeight <= 0 ||
                double.IsNaN(state.LandingHeight) || double.IsInfinity(state.LandingHeight)) return false;
            string hull = (string)actor.Loadout["hull"];
            var hullData = OriginalArt.Catalog["hulls"]?[hull];
            if (hullData == null) return false;
            float size = (float)hullData["size"];
            float scale = (float)SourceDeathParticlePolicy.VoxelSize * size;
            if (scale <= 0 || float.IsNaN(scale) || float.IsInfinity(scale)) return false;
            int stage = actor.Hp < 0 ? 0 : SectorActorVisual.DamageStage(actor.Hp, actor.AppearanceHpMax);
            IReadOnlyList<SourceDeathParticlePolicy.Voxel> voxels;
            try
            {
                voxels = NativeDeathParticles.Snapshot(actor.Loadout, stage,
                    SectorActorVisual.TeamColor(actor.Team, actor.Team), visual.Capital);
            }
            catch (Exception) { return false; }
            if (voxels.Count == 0) return false;
            shipRotation = WorldView.Rotation(state.Rotation);
            float best = float.PositiveInfinity;
            foreach (var voxel in voxels)
            {
                var local = new Vector3((float)voxel.X * scale, (float)voxel.Y * scale, (float)-voxel.Z * scale);
                var rotated = shipRotation * local;
                float lateral = rotated.x * approach.z - rotated.z * approach.x;
                float height = rotated.y + (float)state.LandingHeight - 1.3f;
                float score = lateral * lateral + height * height - 3f * Vector3.Dot(rotated, approach);
                if (score >= best) continue;
                best = score;
                localTip = local;
            }
            if (float.IsInfinity(best) || float.IsNaN(best)) return false;
            selectedActor = actor;
            selectedModel = visual.Model;
            geometry = visual.GeometryKey;
            selectedSpawn = actor.ScopeSpawn;
            return true;
        }

        public bool Visible => !disposed && bot && bot.activeSelf;

        public void FrameCamera(Camera camera)
        {
            float nearHull = Clamp(1f - Vector3.Distance(bot.transform.localPosition, standLocal) / 5f);
            var focus = bot.transform.localPosition;
            focus.y += 1.0f;
            focus = Vector3.Lerp(focus, tipWorldLocal, nearHull * 0.42f);
            float span = Mathf.Max(2.7f, nearHull * Vector3.Distance(standLocal, tipWorldLocal) * 0.75f);
            float distance = span / (Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad / 2f)
                * Mathf.Min(1f, camera.aspect));
            var target = owner.transform.TransformPoint(focus);
            var eye = target + bot.transform.rotation * new Vector3(0.76f, 0.46f, 0.5f) * distance;
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
        }

        public void Tick(Game game, RemoteShip actor, SectorActorVisual visual, float dt)
        {
            if (disposed) return;
            dt = Mathf.Clamp(dt, 0f, 0.05f);
            clock += dt;
            var state = game.Predictor.State;
            if (game.Sector != "hub" || !game.IsAdmittedOwnActor(actor)) { Hide(); return; }
            bool continuity = bot.activeSelf && ReferenceEquals(selectedActor, actor)
                && actor != null && actor.ScopeSpawn == selectedSpawn
                && game.Playing && game.Welcomed && !game.Fatal;
            if (!game.WorldPresentationCurrent && !continuity) { Hide(); return; }

            // Evaluate orbiting disc position on the exact same Hub clock as NativeHubMegastructure.Tick
            double hubSec = CockpitDockGuidance.HubClockSeconds;
            int discIdx = state.DockDiscIndex;
            if (discIdx < 0 || discIdx >= CockpitDockGuidance.DiscCount)
            {
                if (CockpitDockGuidance.TryFindDockDeck(state.Position.X, state.Position.Y, state.Position.Z,
                    out int foundIdx, out _, out _, out _, out _, out _, out _))
                    discIdx = foundIdx;
            }

            bool docked = (game.Docked || state.Parked) && (game.WorldPresentationCurrent || continuity)
                && game.LocalAlive && actor != null && game.IsAdmittedOwnActor(actor) && visual != null
                && visual.Model && !visual.Capital && state.Radius > 0
                && discIdx >= 0 && discIdx < CockpitDockGuidance.DiscCount;

            if (docked && (!bot.activeSelf || returning || activeDisc != discIdx))
            {
                activeDisc = discIdx;
                CockpitDockGuidance.DiscPosition(activeDisc, hubSec, out double dx, out double dy, out double dz);
                Vector3 discOrigin = new Vector3((float)dx, (float)dy, (float)(-dz));
                Vector3 shipPos = WorldView.Position(state.Position);
                Vector3 shipOnDisc = shipPos - discOrigin;
                shipOnDisc.y = 0f;

                // Place the recessed service bay hatch ~18m to the starboard/front-right of the ship on the disc
                Vector3 shipRight = WorldView.Rotation(state.Rotation) * new Vector3(0.85f, 0f, -0.52f);
                shipRight.y = 0f;
                if (shipRight.sqrMagnitude < 0.001f) shipRight = Vector3.right;
                shipRight.Normalize();
                float spawnDist = Mathf.Max((float)state.Radius + 10f, 16f);
                Vector3 candidate = shipOnDisc + shipRight * spawnDist;
                float radial = new Vector2(candidate.x, candidate.z).magnitude;
                if (radial > 168f) candidate = shipOnDisc - shipRight * spawnDist;
                if (new Vector2(candidate.x, candidate.z).magnitude < 30f)
                {
                    Vector3 outDir = shipOnDisc.sqrMagnitude > 1f ? shipOnDisc.normalized : Vector3.right;
                    candidate = outDir * 36f;
                }
                candidate.y = 0f;

                hatchDiscOffset = candidate;
                approach = (hatchDiscOffset - shipOnDisc);
                approach.y = 0f;
                if (approach.sqrMagnitude < 0.0001f) approach = Vector3.right;
                approach.Normalize();

                if (!PickContact(actor, visual, state)) { Hide(); return; }
                progress = 0f;
                lastOpen = 0f;
                duration = Mathf.Max(0.9f, Vector3.Distance(hatchDiscOffset, shipOnDisc) / 14f);
                returning = false;
                hatchRoot.SetActive(true);
                bot.SetActive(true);
            }

            if (!bot.activeSelf || activeDisc < 0 || activeDisc >= CockpitDockGuidance.DiscCount) return;

            CockpitDockGuidance.DiscPosition(activeDisc, hubSec, out double curDx, out double curDy, out double curDz);
            Vector3 discCenter = new Vector3((float)curDx, (float)curDy, (float)(-curDz));
            Vector3 hatchPos = discCenter + hatchDiscOffset;
            hatchRoot.transform.localPosition = hatchPos;

            if (docked)
            {
                if (!ReferenceEquals(selectedActor, actor) || selectedModel != visual.Model || geometry != visual.GeometryKey)
                    if (!PickContact(actor, visual, state)) { Hide(); return; }
                Vector3 shipPos = WorldView.Position(state.Position);
                shipRotation = WorldView.Rotation(state.Rotation);
                float hullScale = (float)SourceDeathParticlePolicy.VoxelSize
                    * (float)OriginalArt.Catalog["hulls"][(string)actor.Loadout["hull"]]["size"] * 0.5f;
                tipWorldLocal = shipPos + shipRotation * localTip + approach * hullScale;
                standLocal = tipWorldLocal + approach * 2.0f;
                standLocal.y = discCenter.y + 0.12f;
            }
            else returning = true;

            progress = Clamp(progress + (returning ? -1f : 1f) * dt / (duration + 0.45f));
            float elapsed = progress * (duration + 0.45f);
            float travel = Clamp((elapsed - 0.45f) / duration);
            float distance = Vector3.Distance(hatchPos, standLocal);
            float open = Clamp(elapsed / 0.18f) * (1f - Clamp(travel * distance / 3.2f - 1f));
            if (Mathf.Abs(open - lastOpen) > 0.0001f) { SlideHatch(open); lastOpen = open; }

            Vector3 xz = Vector3.Lerp(hatchPos, standLocal, travel);
            float liftY = discCenter.y + Mathf.Lerp(-2.1f, 0.14f, Clamp((elapsed - 0.12f) / 0.33f));
            bot.transform.localPosition = new Vector3(xz.x, liftY, xz.z);
            bot.transform.localRotation = Quaternion.Euler(0f, Mathf.Atan2(approach.x, approach.z) * Mathf.Rad2Deg, 0f);

            foreach (var wheel in wheels)
                wheel.localRotation = Quaternion.Euler(0f, -travel * distance / 0.34f * Mathf.Rad2Deg, 90f);

            // Subtle antenna beacon pulse & expressive blinking eyes + visor sweep
            float beaconPulse = 0.78f + 0.35f * Mathf.Abs(Mathf.Sin(clock * 4.2f));
            antennaLamp.localScale = Vector3.one * (0.14f * beaconPulse);
            bool blinking = (clock % 4.3f) > 4.18f;
            float eyeH = blinking ? 0.03f : 0.18f;
            for (int e = 0; e < 2; e++)
                eyes[e].localScale = new Vector3(0.24f, eyeH, 0.06f);
            visorSweep.localPosition = new Vector3(Mathf.Sin(clock * 3.1f) * 0.36f, 0.14f, -0.39f);

            bool working = docked && progress >= 0.999f
                && Math.Abs(state.Position.Y - (curDy + state.LandingHeight)) < 2.2;
            arc.gameObject.SetActive(working);
            scanBeam.gameObject.SetActive(working);
            if (weldLight) weldLight.enabled = working;

            head.localRotation = Quaternion.Euler(
                working ? -6f + 3f * Mathf.Sin(clock * 1.9f) : 0f,
                working ? 8f * Mathf.Sin(clock * 1.3f) : 0f,
                working ? 7f * Mathf.Sin(clock * 2.4f) : 4f);

            if (working)
            {
                Vector3 targetWorld = owner.transform.TransformPoint(tipWorldLocal);
                Vector3 armPosition = arm.position;
                float length = Mathf.Clamp(Vector3.Distance(armPosition, targetWorld), 0.5f, 4.5f);
                arm.rotation = Quaternion.LookRotation(armPosition - targetWorld);
                tool.localScale = new Vector3(0.15f, 0.15f, length);
                tool.localPosition = new Vector3(0f, 0f, -length * 0.5f);
                nozzle.localPosition = new Vector3(0f, 0f, -Mathf.Max(0.22f, length - 0.18f));
                arc.localPosition = new Vector3(0f, 0f, -length);
                float flicker = 0.16f + 0.16f * Mathf.Abs(Mathf.Sin(clock * 23f));
                arc.localScale = Vector3.one * flicker;
                if (weldLight) weldLight.intensity = 2.4f + 2.8f * Mathf.Abs(Mathf.Sin(clock * 29f));

                // Left holo-scanner sweeps gently across the hull
                scannerArm.localRotation = Quaternion.Euler(
                    -12f + 10f * Mathf.Sin(clock * 2.2f),
                    14f * Mathf.Sin(clock * 1.6f),
                    0f);
                holoPad.localRotation = Quaternion.Euler(0f, 0f, clock * 140f);
                scanBeam.localScale = new Vector3(0.46f + 0.12f * Mathf.Sin(clock * 9f), 0.05f, 1.15f);

                sparkTimer -= dt;
                if (sparkTimer <= 0f)
                {
                    sparkTimer = 0.09f;
                    for (int i = 0; i < 3; i++)
                    {
                        int index = sparkCursor++ % SparkCount;
                        sparks[index].gameObject.SetActive(true);
                        sparks[index].localPosition = tipWorldLocal;
                        sparkVelocity[index] = approach * UnityEngine.Random.Range(1.4f, 3.8f)
                            + new Vector3(UnityEngine.Random.Range(-2.0f, 2.0f),
                                UnityEngine.Random.Range(1.4f, 3.8f), UnityEngine.Random.Range(-2.0f, 2.0f));
                        sparkLife[index] = UnityEngine.Random.Range(0.28f, 0.46f);
                    }
                }
            }
            else
            {
                arm.localRotation = Quaternion.Euler(-34f, 0f, 0f);
                nozzle.localPosition = new Vector3(0f, 0f, -0.64f);
                tool.localPosition = new Vector3(0f, 0f, -0.36f);
                tool.localScale = new Vector3(0.15f, 0.15f, 0.72f);
                scannerArm.localRotation = Quaternion.Euler(-28f, 0f, 0f);
            }

            for (int i = 0; i < SparkCount; i++)
            {
                if (sparkLife[i] <= 0f) continue;
                sparkLife[i] -= dt;
                sparkVelocity[i].y -= 6.5f * dt; // subtle gravity arc onto the landing deck
                sparks[i].localPosition += sparkVelocity[i] * dt;
                if (sparkVelocity[i].sqrMagnitude > 0.01f)
                    sparks[i].localRotation = Quaternion.LookRotation(sparkVelocity[i]);
                if (sparkLife[i] <= 0f) sparks[i].gameObject.SetActive(false);
            }

            if (returning && progress <= 0f) Hide();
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
