// Genuine Editor checks of imported source models and the actual WorldView actor path.
// Uses real OriginalArt meshes/materials; never refreshes or writes a golden.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class SectorActorIntegratedChecks
    {
        static GameObject Hull(JObject lo, int stage, Color color, string livery, Transform parent) =>
            OriginalArt.Ship(lo, stage, parent, color);

        static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("Integrated actor: " + message);
        }

        // Game.Accept's e loop consumes JArray ROWS, not a flat JArray of
        // scalar entries. The JArray(JArray) constructor COPIES the row and
        // silently produces the wrong envelope; collection initializer nests it.
        static JObject EventEnvelope(Game game, JArray row) => new JObject
        {
            ["t"] = "e", ["mid"] = game.MatchMid,
            ["e"] = new JArray { row }
        };

        public static void Run()
        {
            // This calls the actual team-aware overload for all 6 ally + 6 enemy cases.
            // The 2 capitals bypass the hull factory and retain source palettes/unit scale.
            SectorActorChecks.RunWithHullFactory(Hull);
            var reference = SectorActorChecks.Reference();
            foreach (JObject c in (JArray)reference["models"])
                if (!SectorActorVisual.IsCapital((string)c["npc"]) && (string)c["teamColor"] == "#3ee8d2")
                    OrdinaryLifetime(c, EnemyCase(reference, (string)c["lo"]["hull"]));
            RunNegativeControls();
            RemoteRotationComparison();
            WorldViewDispatch(reference);
            DeathSpectatorCameraScene(reference);
            Debug.Log("PASS integrated actor cache/config/lifecycle: 6 ordinary hulls, both teams; 5 independent negative controls rejected. No Editor/player FX acceptance implied.");
        }

        // Fresh-scene API integration, not GPU pixels or a network/player session.
        // All older geometry/input assertions remain unchanged and run first.
        static void DeathSpectatorCameraScene(JObject reference)
        {
            JObject ally = null;
            foreach (JObject item in (JArray)reference["models"])
                if ((string)item["lo"]?["hull"] == "fighter"
                    && (string)item["teamColor"] == "#3ee8d2") ally = item;
            Require(ally != null, "death camera missing fighter source fixture");
            var owner = new GameObject("Accepted death camera Editor check");
            WorldView view = null;
            int pixels = QualitySettings.pixelLightCount, cascades = QualitySettings.shadowCascades;
            float distance = QualitySettings.shadowDistance;
            ShadowQuality shadows = QualitySettings.shadows;
            try
            {
                using var session = EditorRemoteFixture.Session();
                session.Generation = 1; // Explicit offline generation, no Connect call.
                var game = new Game(session);
                game.Pump(1);
                game.Accept(new JObject { ["t"] = "welcome", ["pid"] = "death-editor-fixture",
                    ["prof"] = new JObject { ["callsign"] = "Editor" },
                    ["protocol"] = new JObject { ["name"] = "qub3-native", ["major"] = 1, ["minor"] = 4,
                        ["features"] = new JArray("hub-docking", "sector-travel", "combat-fire") } }, 1);
                game.Accept(new JObject { ["t"] = "match", ["mid"] = 20261213,
                    ["mode"] = "hub", ["sector"] = "hub", ["you"] = 41,
                    ["ships"] = new JArray {
                        EditorRemoteFixture.Info(41, 107, "Death camera own", (JObject)ally["lo"], new V3(41, 0, 0)),
                        EditorRemoteFixture.Info(42, 108, "Death camera killer", (JObject)ally["lo"], new V3(100, 0, 0)),
                        EditorRemoteFixture.Info(43, 107, "Death camera teammate", (JObject)ally["lo"], new V3(-100, 0, 0)),
                    },
                    ["nativeFlight"] = new JObject { ["speed"] = 80, ["turn"] = 1, ["radius"] = 3,
                        ["hub"] = true, ["boosting"] = false, ["free"] = 0,
                        ["handling"] = new JObject { ["turn"] = 1, ["brake"] = 1 } } }, 1);
                // Ready this exact Core-created world; never replace its private admission witness.
                var world = game.World;
                world.Ready = true; game.Playing = true;
                Require(game.IsAdmittedOwnActor(game.Ships[game.You]),
                    "camera fixture must use actual private own registration");
                var bridge = new NativeDeathSpectatorCamera();
                bool accepted = false;
                game.OwnDeathSpectatorAccepted += fact => accepted = bridge.AcceptedDeath(game, fact);
                view = owner.AddComponent<WorldView>();
                view.InitializeForEditorChecks();
                view.DeathSpectator = bridge;
                view.Cockpit = true; view.BaseFov = 83;
                view.DeathFrameSeconds = .05; view.DeathSceneSeconds = 2;
                Snapshot(2, true);
                view.Build(world);
                view.Draw(game, new V3(41, 0, 0), 2);
                float aliveFov = view.FlightCamera.fieldOfView;
                var cockpit = view.FlightCamera.GetComponent<CockpitView>();
                Require(cockpit && cockpit.Deck && cockpit.Deck.gameObject.activeSelf,
                    "alive camera fixture did not draw real cockpit");
                V3 WireCamera()
                {
                    var p = view.FlightCamera.transform.position;
                    return new V3(view.OriginX + p.x, view.OriginY + p.y, view.OriginZ - p.z);
                }
                void CheckCamera(V3 expected, string why)
                {
                    // A rebased Unity Transform is float32, unlike Core's doubles.
                    Require(Vector3.Distance(view.FlightCamera.transform.position,
                        view.Relative(expected)) < .01f, why);
                }
                void Snapshot(double seconds, bool alive)
                {
                    var rows = new JArray();
                    foreach (int id in new[] { 41, 42, 43 })
                    {
                        double x = id == 41 ? 41 : id == 42 ? 100 : -100;
                        rows.Add(new JArray(id, x, 0, 0, 0, 0, 0, 1,
                            0, 0, 0, alive || id != 41 ? 100 : 0, 0,
                            id != 41 || alive ? 1 : 0, 0, 3, 0, 0, 0, 0, 0, 0));
                    }
                    game.Accept(new JObject { ["t"] = "s", ["mid"] = game.MatchMid,
                        ["ts"] = seconds * 1000, ["s"] = rows }, seconds);
                }
                var death = new V3(10, 20, 30);
                game.Accept(EventEnvelope(game, new JArray("k", 42, 41,
                    death.X, death.Y, death.Z, 0, 0, 0, 0)), 2.1);
                Require(accepted && bridge.Active && !game.LocalAlive && game.Death.Show,
                    "accepted typed own death did not bind real spectator bridge");
                Snapshot(2.1, false);
                view.BaseFov = 105; // Dead predictor/live-camera fallback must not overwrite alive FOV.
                view.DeathSceneSeconds = 4;
                view.Draw(game, new V3(41, 0, 0), 2.1);
                V3 Orbit() => death + new V3(Math.Cos(view.DeathSceneSeconds * .3) * 45,
                    16, Math.Sin(view.DeathSceneSeconds * .3) * 45);
                CheckCamera(Orbit(), "accepted death did not orbit explicit wire position");
                Require(view.Cockpit && !cockpit.Deck.gameObject.activeSelf,
                    "dead cockpit visibility changed preference or retained living geometry");
                Require(Math.Abs(view.FlightCamera.fieldOfView - aliveFov) < .001,
                    "death camera did not preserve actually drawn living FOV");
                var far = new V3(6000, -1000, 7000);
                // Rebase follows predicted ship position, not the separate interpolated visual.
                // This controlled camera input must NOT change the accepted wire death origin.
                game.Predictor.State.Position = far;
                Snapshot(2.15, false); view.DeathSceneSeconds += .05;
                view.Draw(game, far, 2.15);
                Require(view.OriginX == far.X && view.OriginZ == far.Z,
                    "death camera test did not trigger real floating-origin rebase");
                CheckCamera(Orbit(), "death orbit changed absolute position during origin rebase");
                double clock = 2.15;
                for (int i = 0; i < 26; i++)
                {
                    clock += .05; Snapshot(clock, false); view.DeathSceneSeconds += .05;
                    view.Draw(game, far, clock);
                }
                double radius = (double)OriginalArt.Catalog["hulls"]["fighter"]["r"]
                    * (double)OriginalArt.Catalog["hulls"]["fighter"]["size"];
                double blend = 1 - Math.Exp(-.05 * 8);
                var before = WireCamera();
                var killerDesired = new V3(100, radius + 1.7, radius * 3.1 + 7.5);
                clock += .05; Snapshot(clock, false); view.DeathSceneSeconds += .05;
                view.Draw(game, far, clock);
                CheckCamera(before + (killerDesired - before) * blend,
                    "real camera did not chase current admitted killer after orbit interval");
                bridge.Click(true); // Source gate admission is covered separately by the composed proof.
                before = WireCamera();
                var teammateDesired = new V3(-100, radius + 1.7, radius * 3.1 + 7.5);
                clock += .05; Snapshot(clock, false); view.DeathSceneSeconds += .05;
                view.Draw(game, far, clock);
                CheckCamera(before + (teammateDesired - before) * blend,
                    "admitted spectator switch did not select current teammate");
                view.Freecam = new SourceFreecam();
                Require(view.Freecam.Start(true, far, Q4.Identity, 2, game.Generation,
                    game.WorldEpoch, game.MatchMid, game.Predictor.Spawn, game.Sector),
                    "freecam priority fixture could not start explicit camera-only scaffold");
                clock += .05; Snapshot(clock, false);
                view.Draw(game, far, clock);
                CheckCamera(view.Freecam.Position, "spectator override defeated freecam priority");
                Require(Math.Abs(view.FlightCamera.fieldOfView - view.BaseFov) < .001,
                    "spectator FOV overrode current freecam");
                view.Freecam.Stop();
                game.Accept(EventEnvelope(game, new JArray("sp", 41, 0, 0, 0, 0, 0, 0, 0, 2)), clock + .01);
                var retired = bridge.Sample(game, clock + .01, .05, view.DeathSceneSeconds, WireCamera());
                Require(game.LocalAlive && !retired.Active && !bridge.Active,
                    "accepted respawn retained old spectator scope");
                Debug.Log("PASS actual accepted death camera scene: orbit/killer/teammate, last-rendered FOV, dead cockpit, floating origin, completed prior-camera capture, freecam priority and respawn retirement; synthetic Editor fixture, no GPU/player/device claim");
            }
            finally
            {
                if (view) view.DisposeForEditorChecks();
                UnityEngine.Object.DestroyImmediate(owner);
                QualitySettings.pixelLightCount = pixels; QualitySettings.shadowCascades = cascades;
                QualitySettings.shadowDistance = distance; QualitySettings.shadows = shadows;
            }
        }

        // Wire q4 rounding does not preserve unit length. Unity normalizes the
        // assigned Transform; Angle(raw) would falsely report a direction error.
        static void RemoteRotationComparison()
        {
            var owner = new GameObject("Remote rotation comparison Editor check");
            try
            {
                var source = new Q4(.12, .34, .56, .74);
                var raw = WorldView.Rotation(source);
                owner.transform.rotation = raw;
                Require(Quaternion.Angle(owner.transform.rotation, raw) > .2f,
                    "raw-quaternion comparison negative control did not distinguish normalization");
                Require(NativeRemoteAcceptance.RotationErrorDegrees(owner.transform.rotation, source) <= .2f,
                    "normalized wire rotation falsely differs from assigned Transform");
                owner.transform.rotation = Quaternion.AngleAxis(2, Vector3.up) * raw.normalized;
                Require(NativeRemoteAcceptance.RotationErrorDegrees(owner.transform.rotation, source) > 1,
                    "normalized comparison accepted a genuinely wrong rotation");
                Debug.Log("PASS actual Transform remote quaternion comparison: raw-magnitude negative and wrong-direction negative rejected");
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        // Synthetic presentation fixture using real Game/WorldView/OriginalArt types only.
        // Core's wire/admission/cloak buffer behavior has a separate actual-source regression.
        static void WorldViewDispatch(JObject reference)
        {
            JObject allyCase = null;
            foreach (JObject c in (JArray)reference["models"])
                if ((string)c["lo"]?["hull"] == "fighter" && (string)c["teamColor"] == "#3ee8d2") allyCase = c;
            Require(allyCase != null, "missing original fighter fixture");
            var enemyCase = EnemyCase(reference, "fighter");
            var owner = new GameObject("Actor dispatch Editor check");
            WorldView view = null;
            int pixels = QualitySettings.pixelLightCount, cascades = QualitySettings.shadowCascades;
            float shadowDistance = QualitySettings.shadowDistance;
            ShadowQuality shadows = QualitySettings.shadows;
            try
            {
                view = owner.AddComponent<WorldView>();
                view.InitializeForEditorChecks();
                var world = new World { Ready = true, Sector = "hub" };
                using var session = EditorRemoteFixture.Session();
                var game = EditorRemoteFixture.Admit(session, world, new JArray
                {
                    EditorRemoteFixture.Info(41, 107, "Actor dispatch 41", (JObject)allyCase["lo"], new V3(41, 0, 0)),
                    EditorRemoteFixture.Info(42, 107, "Actor dispatch 42", (JObject)allyCase["lo"], new V3(42, 0, 0)),
                    EditorRemoteFixture.Info(43, 108, "Actor dispatch 43", (JObject)allyCase["lo"], new V3(43, 0, 0)),
                });
                // Preserve original unknown-HP initial mesh case after the admitted snapshot.
                foreach (var ship in game.Ships.Values) ship.Hp = -1;
                void SetLocalAlive(bool alive) => EditorRemoteFixture.Snapshot(game, 2, alive);
                view.Build(world);
                var originalAllyTemplate = OriginalFinishIntegratedChecks.Capture(allyCase, 0);
                var originalEnemyTemplate = OriginalFinishIntegratedChecks.Capture(enemyCase, 0);
                var damagedAllyTemplate = OriginalFinishIntegratedChecks.Capture(allyCase, 1);
                Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "audio invented position before any Draw");
                view.Draw(game, new V3(), 2);
                CheckAudioPreviousDraw(view, game);
                var root = GameObject.Find("Replicated voxel ships");
                Require(root && root.transform.childCount == 3, "actual WorldView did not dispatch all actors");
                var actors = new Dictionary<int, SectorActorVisual>();
                foreach (Transform child in root.transform)
                    foreach (int id in new[] { 41, 42, 43 })
                        if (child.name == "Actor dispatch " + id) actors.Add(id, child.GetComponent<SectorActorVisual>());
                Require(actors.Count == 3, "real actor roots/names missing");
                // Windows30 found the genuine default-on, private grouped mesh here.
                // Check that path FIRST, then restore the original before running
                // every unmodified pinned source-geometry and shield guard below.
                Require(view.EnhancedGraphics && view.VisualMaterials && view.VisualDetail,
                    "enhanced finish shipping defaults are not on");
                var first41 = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, true);
                var first42 = OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 0, true);
                var first43 = OriginalFinishIntegratedChecks.Check(actors[43], enemyCase, 0, true);
                Require(first41 != first42 && first41 != first43 && first42 != first43,
                    "actors share a supposedly private finish mesh");
                var sharedEnvironment = OriginalFinishIntegratedChecks.Environment(actors[41]);
                Require(sharedEnvironment && sharedEnvironment == OriginalFinishIntegratedChecks.Environment(actors[42])
                    && sharedEnvironment == OriginalFinishIntegratedChecks.Environment(actors[43]),
                    "sector finish actors did not share only their private environment");
                OriginalFinishIntegratedChecks.Negatives(actors[41], allyCase);
                OriginalFinishIntegratedChecks.OwnershipNegatives(actors[41], allyCase);
                // Detail is independent of material enablement: a real draw
                // replaces the private mesh and changes the bound shader value.
                view.VisualDetail = false; view.Draw(game, new V3(), 2.01);
                Require(!first41 && !first42 && !first43, "detail rebuild retained old private mesh");
                Require(actors[41].Model.GetComponents<OwnedOriginalFinishMesh>().Length > 1
                    && !actors[41].Model.GetComponents<OwnedOriginalFinishMesh>()[0].Mesh,
                    "detail rebuild did not retain a cleared old owner as expected");
                var lowDetail = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, false);
                view.VisualDetail = true; view.Draw(game, new V3(), 2.02);
                Require(!lowDetail, "detail restore retained low-detail private mesh");
                var second41 = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, true);
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.03);
                OriginalFinishIntegratedChecks.CheckOff(actors[41], allyCase, 0, second41);
                OriginalFinishIntegratedChecks.CheckOff(actors[42], allyCase, 0, first42);
                OriginalFinishIntegratedChecks.CheckOff(actors[43], enemyCase, 0, first43);
                Require(!sharedEnvironment, "off did not release private sector environment");
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                SectorActorChecks.CheckGeometry(actors[42], allyCase);
                SectorActorChecks.CheckGeometry(actors[43], enemyCase);
                // On again: prove an actual new binding, not a permanently disabled feature.
                view.VisualMaterials = true; view.Draw(game, new V3(), 2.04);
                var rebound = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, true);
                Require(rebound != second41, "on again reused a retired mesh");
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.05);
                OriginalFinishIntegratedChecks.CheckOff(actors[41], allyCase, 0, rebound);
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                view.VisualMaterials = true; view.Draw(game, new V3(), 2.06);
                var masterOn = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, true);
                view.EnhancedGraphics = false; view.Draw(game, new V3(), 2.07);
                Require(view.VisualMaterials && !view.EnhancedGraphics,
                    "master gate changed independent materials preference");
                OriginalFinishIntegratedChecks.CheckOff(actors[41], allyCase, 0, masterOn);
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                view.EnhancedGraphics = true; view.Draw(game, new V3(), 2.08);
                var masterRebound = OriginalFinishIntegratedChecks.Check(actors[41], allyCase, 0, true);
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.09);
                OriginalFinishIntegratedChecks.CheckOff(actors[41], allyCase, 0, masterRebound);
                Debug.Log("PASS actual default-on enhanced source finish: positions/normals/source colours/grouped winding/occupancy/AO/material policy/env/detail; independent template, injected negatives, off/on restoration; original pinned geometry unchanged");
                var shieldProxy = actors[41].Model.GetComponentInChildren<ShipShieldProxy>(true);
                Require(shieldProxy, "draw did not create the typed shield proxy");
                var proxyFilter = shieldProxy.GetComponent<MeshFilter>();
                var sharedSphere = proxyFilter.sharedMesh;
                var sourceBody = actors[41].Model.transform.GetChild(0).GetComponent<MeshFilter>();
                try
                {
                    proxyFilter.sharedMesh = sourceBody.sharedMesh;
                    Reject(() => SectorActorChecks.CheckGeometry(actors[41], allyCase),
                        "unowned or malformed shield proxy");
                }
                finally { proxyFilter.sharedMesh = sharedSphere; }
                var impostor = sourceBody.gameObject.AddComponent<ShipShieldProxy>();
                try
                {
                    Reject(() => SectorActorChecks.CheckGeometry(actors[41], allyCase),
                        "unowned or malformed shield proxy");
                }
                finally { UnityEngine.Object.DestroyImmediate(impostor); }
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                Debug.Log("PASS shield proxy ownership negatives: wrong mesh and marker on source body refused; original source geometry rechecked");

                Require(actors[41].gameObject.activeSelf && actors[42].gameObject.activeSelf
                    && actors[43].gameObject.activeSelf, "admitted typed remote actors were hidden at first draw");
                SetLocalAlive(false); view.Draw(game, new V3(), 2.1);
                Require(!actors[41].gameObject.activeSelf, "own mesh ignored authoritative dead flag");
                SetLocalAlive(true); view.Cockpit = true; view.Draw(game, new V3(), 2.2);
                if (actors[41].gameObject.activeSelf)
                {
                    bool anyVisible = false, anyShadowOnly = false;
                    foreach (var r in actors[41].GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (!r.enabled) continue;
                        if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly) anyShadowOnly = true;
                        else anyVisible = true;
                    }
                    Require(!anyVisible && anyShadowOnly, "cockpit own-mesh must be ShadowsOnly when active");
                }
                view.Cockpit = false; game.Ships[43].Hidden = true; view.Draw(game, new V3(), 2.3);
                Require(actors[41].gameObject.activeSelf && !actors[43].gameObject.activeSelf
                    && actors[42].gameObject.activeSelf, "cloak visibility affected wrong actor");
                Require(!view.TryCombatAudioPreviousRemotePosition(game, 43, out _), "hidden remote exposed beam audio position");
                game.Ships[43].Hidden = false; game.Ships[43].Team = 107; view.Draw(game, new V3(), 2.4);
                // Current typed death wins over the delayed previously alive pose.
                EditorRemoteFixture.Snapshot(game, 2.41, true, false); view.Draw(game, new V3(), 2.42);
                Require(!actors[43].gameObject.activeSelf && actors[42].gameObject.activeSelf,
                    "latest dead remote flags did not hide the previously visible actor");
                Require(!view.TryCombatAudioPreviousRemotePosition(game, 43, out _), "dead remote exposed beam audio position");
                EditorRemoteFixture.Snapshot(game, 2.43, true); view.Draw(game, new V3(), 2.44);
                Require(actors[43].gameObject.activeSelf, "fresh alive row did not restore remote actor");
                SectorActorChecks.CheckGeometry(actors[43], allyCase);
                var model = actors[42].Model;
                game.Ships[42].Hp = 75; view.Draw(game, new V3(), 2.5);
                Require(actors[42].Model == model, "exact75% threshold remeshed source stage0");
                game.Ships[42].Hp = 74; view.Draw(game, new V3(), 2.6);
                Require(actors[42].Model != model, "below75% failed to dispatch damaged hull");
                view.VisualMaterials = true; view.Draw(game, new V3(), 2.61);
                var damagedFinish = OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 1, true);
                damagedAllyTemplate.Verify();
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.62);
                OriginalFinishIntegratedChecks.CheckOff(actors[42], allyCase, 1, damagedFinish);
                // Original pirate browser policy:720/1200 is stage1, not720/900 stage0.
                model = actors[42].Model;
                game.Ships[42].Hp = 720; game.Ships[42].HpMax = 900;
                game.Ships[42].AppearanceHpMax = 1200;
                view.Draw(game, new V3(), 2.7);
                Require(actors[42].Model == model && game.Ships[42].HpMax == 900,
                    "pirate browser damage stage silently used authoritative readout max");
                Require((view.FlightCamera.cullingMask & ((1 << 28) | (1 << 29))) == 0,
                    "actor dispatch exposed collection/cockpit offscreen layers");
                // Accepted typed loadout event: change only the trim to a catalog
                // finish, then restore the exact original pinned loadout. This
                // exercises the fourth paint group without editing source art.
                var sourceLoadout = (JObject)allyCase["lo"];
                int customTrim = -1;
                var paints = (JArray)OriginalArt.Catalog["paints"];
                for (int i = 0; i < paints.Count; i++)
                    if (paints[i] is JArray row && row.Count > 2 && row[2]?.Type == JTokenType.String
                        && OriginalFinishSurfacePolicy.TryPaint(OriginalArt.Catalog, i, out _))
                    { customTrim = i; break; }
                Require(customTrim >= 0, "source catalog has no finish paint for trim test");
                var customLoadout = (JObject)sourceLoadout.DeepClone(); customLoadout["trim"] = customTrim;
                var customCase = (JObject)allyCase.DeepClone(); customCase["lo"] = customLoadout.DeepClone();
                void AcceptedLoadout(JObject lo, double now)
                {
                    game.Accept(EventEnvelope(game, new JArray("lo", 42, lo.DeepClone(), null, null,
                        new JObject { ["hp"] = 100, ["sh"] = 0, ["visualHp"] = 100 })), now);
                    // Verify actual Core e.lo admission and conservative invalidation.
                    Require(JToken.DeepEquals(game.Ships[42].Loadout, lo)
                        && game.Ships[42].Hp == -1 && !game.TryRemotePose(42, now, out _),
                        "current-MID Core did not accept and invalidate remote loadout");
                    // A real e.lo invalidates remote motion and HP. A NEW
                    // accepted snapshot is needed before the actor is drawable.
                    EditorRemoteFixture.Snapshot(game, now + .005, true);
                    Require(game.TryRemotePose(42, now + .007, out _),
                        "fresh typed snapshot did not restore scoped remote pose");
                }
                game.Ships[42].Hp = 100;
                game.Ships[42].HpMax = game.Ships[42].AppearanceHpMax = 100;
                view.VisualMaterials = true;
                view.Draw(game, new V3(), 2.75);
                var beforeLoadout = OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 0, true);
                AcceptedLoadout(customLoadout, 2.76); view.Draw(game, new V3(), 2.77);
                Require(!beforeLoadout, "loadout did not retire the previous finish mesh");
                var customFinish = OriginalFinishIntegratedChecks.Check(actors[42], customCase, 0, true);
                AcceptedLoadout(sourceLoadout, 2.78); view.Draw(game, new V3(), 2.79);
                Require(!customFinish, "original loadout restore retained custom finish mesh");
                var originalFinish = OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 0, true);

                // Cloak owns the renderer; it does not consume or destroy the
                // still-private mesh. Removing the typed cloak restores its
                // source finish, not a cached cloak material or template edit.
                var remote = game.Ships[42]; int? flags = remote.SnapshotFlags;
                remote.SnapshotFlags = (flags ?? 1) | 128;
                view.Draw(game, new V3(), 2.80);
                var cloakBody = actors[42].Model.transform.GetChild(0).GetComponent<MeshRenderer>();
                Require(cloakBody && cloakBody.sharedMaterial.shader.name == "QUB3/ShipSurfaceCloak"
                    && originalFinish && OriginalFinishIntegratedChecks.CurrentOwner(actors[42].Model,
                        actors[42].Model.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh).Mesh == originalFinish,
                    "typed ally cloak failed to own material above private finish");
                remote.SnapshotFlags = flags; view.Draw(game, new V3(), 2.81);
                Require(OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 0, true) == originalFinish,
                    "uncloak did not restore the same private finish");

                // Real livery owner changes the body shader; enhanced finish must
                // not overwrite that different owner. Revert via the same typed
                // fixture, then prove original source/finish returns on a new mesh.
                void AcceptedLivery(string id, double now)
                {
                    game.Accept(EventEnvelope(game, new JArray("livery", 42, id)), now);
                    Require(game.Ships[42].Livery == id,
                        "current-MID Core did not accept remote livery");
                }
                AcceptedLivery("skill-mining", 2.82); view.Draw(game, new V3(), 2.83);
                Require(!originalFinish && actors[42].Model.GetComponent<OwnedShipLiveryMesh>()?.Mesh,
                    "livery did not retire prior private finish or create its own mesh");
                var liveryBody = actors[42].Model.transform.GetChild(0).GetComponent<MeshRenderer>();
                Require(liveryBody.sharedMaterial.shader.name == "QUB3/ShipLiveryFinish",
                    "finish overwrote livery's material ownership");
                AcceptedLivery(null, 2.84); view.Draw(game, new V3(), 2.85);
                var afterLivery = OriginalFinishIntegratedChecks.Check(actors[42], allyCase, 0, true);
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.86);
                OriginalFinishIntegratedChecks.CheckOff(actors[42], allyCase, 0, afterLivery);
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                SectorActorChecks.CheckGeometry(actors[43], allyCase);

                // Explicit current-MID Core event re-registers the SAME numeric id
                // as a new RemoteShip object; never spoof its private admission.
                var previousIdentity = game.Ships[42];
                game.Accept(EventEnvelope(game, new JArray("add", EditorRemoteFixture.Info(42, 107,
                    "Actor dispatch 42", sourceLoadout, new V3(42, 0, 0)))), 2.87);
                Require(!ReferenceEquals(previousIdentity, game.Ships[42]), "Core did not accept actor re-registration");
                EditorRemoteFixture.Snapshot(game, 2.88, true);
                view.VisualMaterials = true; view.Draw(game, new V3(), 2.89);
                var reused = GameObject.Find("Replicated voxel ships");
                SectorActorVisual fresh = null;
                foreach (Transform child in reused.transform)
                    if (child.gameObject.activeSelf && child.name == "Actor dispatch 42")
                        fresh = child.GetComponent<SectorActorVisual>();
                Require(fresh && fresh != actors[42], "numeric id reuse retained the detached actor root");
                var newIdentityMesh = OriginalFinishIntegratedChecks.Check(fresh, allyCase, 0, true);
                view.VisualMaterials = false; view.Draw(game, new V3(), 2.90);
                OriginalFinishIntegratedChecks.CheckOff(fresh, allyCase, 0, newIdentityMesh);
                SectorActorChecks.CheckGeometry(fresh, allyCase);
                originalAllyTemplate.Verify(); originalEnemyTemplate.Verify(); damagedAllyTemplate.Verify();
                Debug.Log("PASS actual finish lifetime: accepted trim finish/loadout restore, typed ally cloak, livery ownership, current-MID actor re-registration, original stage/source checks; synthetic fixture, not network/player acceptance");
                Debug.Log("PASS actual WorldView actor dispatch: both teams, unknown/exact75/below75 health, own dead/cockpit hide, remote cloak/death, team change, BOTH28+29 excluded; synthetic Editor fixture, not network/player acceptance.");
            }
            finally
            {
                if (view) view.DisposeForEditorChecks();
                UnityEngine.Object.DestroyImmediate(owner);
                QualitySettings.pixelLightCount = pixels; QualitySettings.shadowCascades = cascades;
                QualitySettings.shadowDistance = shadowDistance; QualitySettings.shadows = shadows;
            }
        }

        // Same genuine admitted Game and actual drawn Transform, not a receipt-time pose mock.
        static void CheckAudioPreviousDraw(WorldView view, Game game)
        {
            Require(view.TryCombatAudioPreviousRemotePosition(game, 42, out var previous)
                && previous == view.Relative(new V3(42, 0, 0)), "drawn remote audio position missing");
            Require(!view.TryCombatAudioPreviousRemotePosition(game, game.You, out _), "own ship became remote positional audio");
            var actor = game.Ships[42];
            var latest = actor.Samples[actor.Samples.Count - 1];
            V3 p = latest.P;
            latest.P = new V3(900, 800, 700);
            Require(view.TryCombatAudioPreviousRemotePosition(game, 42, out var retained)
                && retained == previous, "new receipt moved previously drawn audio position");
            latest.P = new V3(double.NaN, 0, 0);
            Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "nonfinite sample exposed sound position");
            latest.P = p;
            var velocity = latest.Velocity; latest.Velocity = null;
            Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "unknown motion reused stale draw");
            latest.Velocity = velocity;
            var flags = actor.SnapshotFlags; actor.SnapshotFlags = null;
            Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "unknown latest flags reused stale draw");
            actor.SnapshotFlags = flags;
            actor.ScopeSpawn++;
            Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "respawn reused previous drawn pose");
            actor.ScopeSpawn--;
            game.Ships[42] = new RemoteShip { Id = 42 };
            Require(!view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "id reuse retained old actor draw");
            game.Ships[42] = actor;
            Require(view.TryCombatAudioPreviousRemotePosition(game, 42, out _), "restored scoped draw remained unavailable");
            Debug.Log("PASS actual prior-drawn combat audio position: before-draw/own/receipt-motion/nonfinite/unknown-V/unknown-flags/respawn/id-reuse guards; synthetic Editor fixture, not playback");
        }

        static JObject EnemyCase(JObject reference, string hull)
        {
            foreach (JObject c in (JArray)reference["models"])
                if ((string)c["lo"]?["hull"] == hull && (string)c["teamColor"] == "#ff5a4c") return c;
            throw new Exception("Missing reviewed enemy reference: " + hull);
        }

        // Exclude source landing gear primitives: this cache assertion concerns shipGeo.
        sealed class Shared
        {
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public readonly List<Material> Materials = new List<Material>();
            public Shared(GameObject model, LandingGear gear = null)
            {
                foreach (var f in model.GetComponentsInChildren<MeshFilter>(true))
                    if (!gear || !f.transform.IsChildOf(gear.Assembly)) Meshes.Add(f.sharedMesh);
                foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
                    if (!gear || !r.transform.IsChildOf(gear.Assembly)) Materials.AddRange(r.sharedMaterials);
                Require(Meshes.Count > 0 && Materials.Count > 0, "no actual cached resources");
            }
            public void Alive()
            {
                foreach (var m in Meshes) Require(m, "teardown destroyed a shared cached mesh");
                foreach (var m in Materials) Require(m, "teardown destroyed a shared cached material");
            }
            public void Same(Shared b)
            {
                Require(Meshes.Count == b.Meshes.Count && Materials.Count == b.Materials.Count, "cached resource layout changed");
                for (int i = 0; i < Meshes.Count; i++) Require(Meshes[i] == b.Meshes[i], "same-team clone lost shared mesh");
                for (int i = 0; i < Materials.Count; i++) Require(Materials[i] == b.Materials[i], "clone lost shared material");
            }
        }

        static SectorActorVisual Create(JObject c, Color color) => SectorActorVisual.Create(
            null, "Authoritative NPC name is not a faction", (JObject)c["lo"], 0, color, "", null, Hull
        );

        static void OrdinaryLifetime(JObject allyCase, JObject enemyCase)
        {
            Color ally = SectorActorVisual.TeamColor(7, 7), enemy = SectorActorVisual.TeamColor(9, 7);
            SectorActorVisual a = null, b = null, clone = null;
            GameObject legacy = null;
            try
            {
                a = Create(allyCase, ally);
                b = Create(enemyCase, enemy);
                SectorActorChecks.CheckGeometry(a, allyCase);
                SectorActorChecks.CheckGeometry(b, enemyCase);
                var allyShared = new Shared(a.Model, a.Gear);
                var enemyShared = new Shared(b.Model, b.Gear);
                bool partitioned = allyShared.Meshes.Count != enemyShared.Meshes.Count;
                for (int i = 0; i < Math.Min(allyShared.Meshes.Count, enemyShared.Meshes.Count); i++)
                    partitioned |= allyShared.Meshes[i] != enemyShared.Meshes[i];
                Require(partitioned, "ally/enemy share a color-baked mesh cache entry");
                clone = Create(allyCase, ally);
                allyShared.Same(new Shared(clone.Model, clone.Gear));
                UnityEngine.Object.DestroyImmediate(a.gameObject); a = null;
                allyShared.Alive(); enemyShared.Alive();
                SectorActorChecks.CheckGeometry(clone, allyCase);
                // Existing 3-argument call remains ally-compatible and shares its cache.
                legacy = OriginalArt.Ship((JObject)allyCase["lo"], 0, null);
                allyShared.Same(new Shared(legacy));
                UnityEngine.Object.DestroyImmediate(legacy); legacy = null;
                allyShared.Alive();

                var position = new Vector3(12, -34, 56);
                var rotation = Quaternion.Euler(17, 23, -31);
                clone.transform.SetPositionAndRotation(position, rotation);
                clone.gameObject.SetActive(false);
                var old = clone.Model;
                string key = clone.GeometryKey;
                Require(!clone.Configure(null, "Server renamed dreadnought (ordinary)", (JObject)allyCase["lo"], 0, ally, "", Hull)
                    && clone.Model == old && clone.GeometryKey == key && !clone.Capital, "name guessed faction/kind or remeshed");
                Require(clone.Configure(null, "Server renamed dreadnought (ordinary)", (JObject)enemyCase["lo"], 0, enemy, "", Hull), "team change failed to remesh");
                enemyShared.Same(new Shared(clone.Model, clone.Gear));
                SectorActorChecks.CheckGeometry(clone, enemyCase);
                key = clone.GeometryKey;
                Require(clone.Configure(null, clone.DisplayName, (JObject)enemyCase["lo"], 0, enemy, "server/livery", Hull)
                    && key != clone.GeometryKey && clone.Livery == "server/livery", "livery key was discarded");
                // Decals are deferred; same source mesh resources are expected, not livery parity.
                enemyShared.Same(new Shared(clone.Model, clone.Gear));
                Require(clone.Configure(null, clone.DisplayName, (JObject)enemyCase["lo"], 1, enemy, "server/livery", Hull), "damage-stage change was discarded");
                Require(clone.Configure(null, clone.DisplayName, (JObject)enemyCase["lo"], 0, enemy, "", Hull), "damage-stage restore was discarded");
                SectorActorChecks.CheckGeometry(clone, enemyCase);
                Require(clone.transform.position == position && Quaternion.Angle(clone.transform.rotation, rotation) < 1e-4f
                    && !clone.gameObject.activeSelf, "configuration replaced authoritative pose/visibility");
                Require(clone.GetComponentsInChildren<OwnedUnityResources>(true).Length == 0, "cached actor gained unique mesh ownership");
                // Return to ally after an enemy cache hit; enemy resources must remain intact.
                Require(clone.Configure(null, clone.DisplayName, (JObject)allyCase["lo"], 0, ally, "", Hull), "enemy-to-ally change lost");
                allyShared.Same(new Shared(clone.Model, clone.Gear));
                SectorActorChecks.CheckGeometry(clone, allyCase);
                enemyShared.Alive(); allyShared.Alive();
                UnityEngine.Object.DestroyImmediate(clone.gameObject); clone = null;
                UnityEngine.Object.DestroyImmediate(b.gameObject); b = null;
                enemyShared.Alive(); allyShared.Alive();
            }
            finally
            {
                if (a) UnityEngine.Object.DestroyImmediate(a.gameObject);
                if (b) UnityEngine.Object.DestroyImmediate(b.gameObject);
                if (clone) UnityEngine.Object.DestroyImmediate(clone.gameObject);
                if (legacy) UnityEngine.Object.DestroyImmediate(legacy);
            }
        }

        static void Reject(Action action, string expected)
        {
            try { action(); }
            catch (Exception e)
            {
                Require(e.Message.Contains(expected), "negative rejected for wrong reason: " + e.Message);
                return;
            }
            throw new Exception("Negative control was accepted: " + expected);
        }

        // Independent fault injection: real source meshes, never fake renderers or edited assets.
        // Public so coordinator can run negatives separately in the same genuine Editor profile.
        public static void RunNegativeControls()
        {
            Reject(() => SectorActorChecks.RunWithHullFactory(
                (lo, stage, color, livery, parent) => OriginalArt.Ship(lo, stage, parent)
            ), "original source vertex color differs"); // former ally-only path must fail enemy samples
            Reject(() => SectorActorChecks.RunWithHullFactory(
                (lo, stage, color, livery, parent) => OriginalArt.Ship(lo, stage, parent,
                    SectorActorVisual.TeamColor(color.r < .5f ? 1 : 0, 0))
            ), "original source vertex color differs"); // swapped team path must fail ally samples
            Reject(() => SectorActorChecks.RunWithHullFactory(
                (lo, stage, color, livery, parent) => OriginalArt.Ship(lo, 3, parent, color)
            ), "original triangle count differs"); // wrong damage mesh must not pass stage-0 reference
            var c = (JObject)SectorActorChecks.Reference()["models"][0];
            var capital = SectorActorVisual.Create((string)c["npc"], "Capital negative", null, 0, Color.white, "", null, null);
            try
            {
                capital.Model.transform.localScale = Vector3.one * 2;
                Reject(() => SectorActorChecks.CheckGeometry(capital, c), "original full-size bounds or source handedness differs");
                capital.Model.transform.localScale = Vector3.one;
                var wrongColor = (JObject)c.DeepClone();
                float oldColor = (float)wrongColor["samples"][0]["c"][0];
                wrongColor["samples"][0]["c"][0] = oldColor + .125f;
                Reject(() => SectorActorChecks.CheckGeometry(capital, wrongColor), "original source vertex color differs");
                // Original fixture object/file was never mutated; recheck genuine source case.
                SectorActorChecks.CheckGeometry(capital, c);
            }
            finally { UnityEngine.Object.DestroyImmediate(capital.gameObject); }
        }
    }
}
