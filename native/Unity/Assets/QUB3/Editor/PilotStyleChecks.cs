using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Qub3.UnityClient.Editor
{
    // Edit-mode checks use the real actor/template factory and the actual cockpit
    // meshes. No account, PlayerPrefs, input device, scene or dependency on Play.
    public static class PilotStyleChecks
    {
        const string Alien = "120103", Robot = "221431";
        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }

        static Mesh Head(GameObject ship, string hull) =>
            ship.transform.Find(hull + " pilot/Head pilot").GetComponent<MeshFilter>().sharedMesh;

        static void Actors()
        {
            var team = SectorActorVisual.TeamColor(1, 0);
            SectorActorVisual.HullFactory factory = (lo, stage, tint, _, parent) => OriginalArt.Ship(lo, stage, parent, tint);
            var loadout = new JObject { ["hull"] = "fighter", ["wep"] = "laser", ["skin"] = "" };
            var a = SectorActorVisual.Create(null, "A", loadout, 0, team, "", null, factory);
            var b = SectorActorVisual.Create(null, "B", loadout, 0, team, "", null, factory);
            Mesh leased = null;
            try
            {
                b.PresentPilot(Alien, true, .016f);
                leased = Head(b.Model, "fighter");
                Check(leased && leased != Head(a.Model, "fighter"), "pilot b changed a or default template");
                int cases = 0;
                foreach (var entry in (JObject)OriginalArt.Catalog["hulls"])
                for (int stage = 0; stage < 4; stage++)
                {
                    string id = entry.Key;
                    loadout["hull"] = id;
                    a.gameObject.SetActive(false);
                    a.Configure(null, "A", loadout, stage, team, "", factory);
                    var model = a.Model;
                    a.PresentPilot(Alien, false, .016f);
                    a.gameObject.SetActive(true);
                    Check(Head(model, id) == leased, id + ": inactive swap did not reuse live mesh");
                    var yoke = model.transform.Find(id + " pilot/Yoke pilot");
                    a.PresentPilot(Robot, true, .016f);
                    Check(model == a.Model && leased && Head(model, id) != leased, id + ": pilot remeshed ship or peer");
                    a.transform.Rotate(2, 0, 2);
                    a.PresentPilot(Robot, true, .016f);
                    Check(Quaternion.Angle(yoke.localRotation, Quaternion.identity) > .01f, id + ": fixed arms");
                    a.PresentPilot(Robot, false, .016f);
                    Check(Quaternion.Angle(yoke.localRotation, Quaternion.identity) < .01f, id + ": stale pose");
                    Check(!model.GetComponentInChildren<Collider>(true), id + ": cosmetic gained collider");
                    cases++;
                }
                Check(cases == 64, "expected all 16 hulls in all four damage stages");
                Check(Head(b.Model, "fighter") == leased, "peer contaminated by a swap");
            }
            finally
            {
                Object.DestroyImmediate(a.gameObject);
                Object.DestroyImmediate(b.gameObject);
            }
            Check(!leased, "last actor did not release its non-template style");
        }

        static void Deck()
        {
            var go = new GameObject("Pilot overlay checks");
            var camera = go.AddComponent<Camera>();
            var view = go.AddComponent<CockpitView>();
            try
            {
                camera.enabled = false;
                view.Initialize();
                int baseCount = view.MeshCount;
                foreach (string id in new[] { "crumbpod", "whale", "hub", "hula" })
                foreach (var aspect in new[] { 4f / 3, 16f / 9, 21f / 9 })
                foreach (var fov in new[] { 60, 70, 95 })
                {
                    camera.aspect = aspect;
                    camera.fieldOfView = fov;
                    view.Draw(true, camera, false, false, 1, -1, 1, Robot, id);
                    var controls = go.transform.Find("Cockpit pilot controls");
                    var spring = Array.Find(controls.GetComponentsInChildren<Transform>(), t => t.name == "Spring");
                    Check(spring && (spring.Find("Hips") != null) == (id == "hula"), id + ": missing pivot");
                    Check(!spring.GetComponentInParent<Collider>(), "non-cosmetic figure");
                    Check(view.MeshCount == baseCount && view.ScreenMaterials.Count == 5, "instruments changed");
                    var shelf = controls.Find("Dashboard mount/Starboard dashboard shelf");
                    Check(shelf, id + ": missing dashboard shelf");
                    foreach (var mesh in shelf.GetComponentsInChildren<MeshFilter>())
                    foreach (var v in mesh.sharedMesh.vertices)
                    {
                        var p = controls.InverseTransformPoint(mesh.transform.TransformPoint(v));
                        Check(p.z > 0 && p.y / p.z > -.49f, "dashboard support crosses the pilot's hand lane");
                    }
                    foreach (var mesh in spring.GetComponentsInChildren<MeshFilter>())
                    foreach (var v in mesh.sharedMesh.vertices)
                    {
                        var p = controls.InverseTransformPoint(mesh.transform.TransformPoint(v));
                        Check(p.z > 0 && p.x / p.z > .89f && p.y / p.z < -.12f, "figure in instrument or aim lane");
                    }
                    Check(view.OverlayRendererCount > baseCount && view.WithholdForComposite(), "no reduced render path");
                    view.RestoreAfterComposite();
                    for (int i = baseCount; i < view.OverlayRendererCount; i++)
                        Check(view.OverlayRenderer(i).enabled && view.OverlayMesh(i), "lost composite mesh");
                }
                view.Draw(true, camera, true, true, look: Alien, dashboard: PilotStyle.None);
                Check(!Array.Exists(go.GetComponentsInChildren<Transform>(), t => t.name == "Spring"), "clear left a figure");
                view.Hide();
                Check(go.GetComponentsInChildren<MeshRenderer>().Length == 0, "hidden deck still visible");
            }
            finally
            {
                view.Release();
                Object.DestroyImmediate(go);
            }
        }

        static void Creator()
        {
            // Same input dispatcher as the interactive menu; no simulated consent.
            var profile = new JObject { ["pilotLook"] = PilotStyle.DefaultLook, ["pilotConfirmed"] = false };
            var right = new MenuPadPulse(false, false, false, true);
            var down = new MenuPadPulse(false, true, false, false);
            using (var draft = new NativePilotStudio(profile))
            {
                for (int i = 0; i < 6; i++)
                {
                    Check(draft.Navigate(null, null, right) == NativePilotStudio.Intent.None, "selection saved");
                    draft.Navigate(null, null, down);
                }
                Check(draft.Look == "111134" && !PilotStyle.Confirmed(profile), "draft or profile mutated");
                Check(draft.Navigate(default, false, true) == NativePilotStudio.Intent.Save, "Save not reachable");
                Check(draft.Navigate(default, true, false) == NativePilotStudio.Intent.Back, "no way out");
                draft.Saving = true;
                Check(draft.Navigate(default, true, false) == NativePilotStudio.Intent.Back, "pending command traps input");
            }
            using (var shelf = new NativePilotStudio(profile, "fighter"))
            {
                Check(shelf.Figure == PilotStyle.Starter && !shelf.CanSave, "missing starter");
                foreach (var id in new[] { "whale", "hub", "hula", "none" })
                {
                    shelf.Navigate(null, null, right);
                    Check(shelf.Figure == id && shelf.CanSave == (id == PilotStyle.None), "choice bypassed lock");
                }
            }
            Debug.Log("PASS pilot creator: six directional edits, dashboard choices, locks, Back even pending, no automatic consent");
        }

        public static void Run()
        {
            Creator();
            Actors();
            Deck();
            Debug.Log("PASS pilots: 64 hidden hull/stage swaps, 2 actors, pose, mesh sharing/release; 36 dashboard projections, 5 screens, composite, clear and hide");
        }
    }
}
