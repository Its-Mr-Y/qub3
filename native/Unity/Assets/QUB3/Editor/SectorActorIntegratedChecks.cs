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
            Debug.Log("PASS integrated actor cache/config/lifecycle: 6 ordinary hulls, both teams; 5 independent negative controls rejected. No Editor/player FX acceptance implied.");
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
                SectorActorChecks.CheckGeometry(actors[41], allyCase);
                SectorActorChecks.CheckGeometry(actors[42], allyCase);
                SectorActorChecks.CheckGeometry(actors[43], enemyCase);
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
                Require(!actors[41].gameObject.activeSelf, "cockpit own-mesh hiding regressed");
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
                // Original pirate browser policy:720/1200 is stage1, not720/900 stage0.
                model = actors[42].Model;
                game.Ships[42].Hp = 720; game.Ships[42].HpMax = 900;
                game.Ships[42].AppearanceHpMax = 1200;
                view.Draw(game, new V3(), 2.7);
                Require(actors[42].Model == model && game.Ships[42].HpMax == 900,
                    "pirate browser damage stage silently used authoritative readout max");
                Require((view.FlightCamera.cullingMask & ((1 << 28) | (1 << 29))) == 0,
                    "actor dispatch exposed collection/cockpit offscreen layers");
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
