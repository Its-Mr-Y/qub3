using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Read-only scoped bridge and view. The host binds an accepted own-death event,
    // authorizes spectator clicks, and invokes it inside WorldView before camera consumers.
    public sealed class NativeDeathSpectatorCamera
    {
        readonly DeathSpectatorCameraPolicy policy = new DeathSpectatorCameraPolicy();
        readonly List<SpectatorActor> actors = new List<SpectatorActor>();
        RemoteShip ownActor; // The exact own registration that witnessed this death.
        long ownOrder;
        GUIStyle label;
        string visibleLabel;
        bool hasLastCamera;
        V3 lastCamera;
        float lastAliveFov;
        bool hasAliveFov;
        public bool Active => policy.Active;

        static string Name(JToken value) => value?.Type == JTokenType.String ? (string)value : null;
        static string HullName(string key) => key == null ? null : Name(StationUI.Catalog?["HULLS"]?[key]?["name"]);
        static string WeaponName(string key) => key == null ? null : Name(StationUI.Catalog?["WEAPONS"]?[key]?["name"]);
        static double Radius(string hull)
        {
            var row = hull == null ? null : OriginalArt.Catalog?["hulls"]?[hull];
            if (row?["r"] == null || row["size"] == null) return 0;
            double r = (double)row["r"] * (double)row["size"];
            return DeathSpectatorCameraPolicy.Finite(r) && r > 0 ? r : 0;
        }

        static bool Scope(Game game, out SpectatorScope scope)
        {
            scope = default;
            if (game == null || game.Session == null || !game.Session.Connected
                || game.Fatal || !game.Playing || !game.World.Ready
                || game.Generation != game.Session.Generation || !game.Death.Show
                || game.LocalAlive || game.MatchMid < 0 || game.Predictor.Spawn < 0
                || !game.Ships.TryGetValue(game.You, out var own)
                || own.Id != game.You || own.ScopeGeneration != game.Generation
                || own.ScopeWorldEpoch != game.WorldEpoch || own.ScopeMid != game.MatchMid
                || own.ScopeSpawn != game.Predictor.Spawn || own.Team < 0
                || !game.IsAdmittedOwnActor(own)
                || !game.Death.HasShip || game.Death.Generation != game.Generation
                || game.Death.Epoch != game.WorldEpoch || game.Death.Ship != game.You
                || game.Death.Spawn != game.Predictor.Spawn) return false;
            scope = new SpectatorScope(game.Generation, game.WorldEpoch, game.MatchMid,
                game.You, game.Predictor.Spawn, own.Team);
            return scope.Valid;
        }

        public bool AcceptedDeath(Game game, SpectatorDeathFact fact)
        {
            if (!Scope(game, out var current) || !fact.Scope.Same(current) || policy.Active) return false;
            // Only exact accepted event keys can become labels. The immutable
            // original catalog is a local display map, not server kill authority.
            hasLastCamera = false;
            if (!game.Ships.TryGetValue(game.You, out var acceptedActor)
                || !game.IsAdmittedOwnActor(acceptedActor) || acceptedActor.AdmissionOrder <= 0) return false;
            bool began = policy.Begin(current, true, fact.Position, fact.OwnRotation, fact.KillerId,
                fact.KillSlot, fact.KillerOrder, fact.KillerSpawn, fact.KillerName, HullName(fact.KillerHullKey),
                WeaponName(fact.KillerWeaponKey), fact.AdmittedKillerRotation);
            if (began) { ownActor = acceptedActor; ownOrder = acceptedActor.AdmissionOrder; }
            return began;
        }

        public bool Current(Game game) => policy.Active && Scope(game, out _)
            && game.Ships.TryGetValue(game.You, out var admitted)
            && ReferenceEquals(ownActor, admitted) && admitted.AdmissionOrder == ownOrder
            && game.IsAdmittedOwnActor(admitted);

        public void Click(bool hostAdmitted) => policy.Click(hostAdmitted);
        public void Clear() { Retire(); hasAliveFov = false; }
        public void Retire() { policy.Clear(); visibleLabel = null; actors.Clear();
            ownActor = null; ownOrder = 0; hasLastCamera = false; }

        // Browser camUpdate adjusts FOV only in the alive branch. WorldView observes its completed living camera before any death override.
        // This FOV cannot be inferred from the dead predictor or an inactive freecam.
        public void ObserveAlive(WorldView view, bool ownAlive)
        {
            if (!ownAlive || view?.FlightCamera == null || (view.Freecam?.Active ?? false)) return;
            float fov = view.FlightCamera.fieldOfView;
            if (fov > 1 && fov < 179 && !float.IsNaN(fov) && !float.IsInfinity(fov))
            { lastAliveFov = fov; hasAliveFov = true; }
        }

        // Use ONLY the latest currently admitted remote pose and its exact actor
        // scope. Game.TryRemotePose denies hidden, dead, old-world, old-spawn and
        // missing server-time snapshots; the policy independently checks scope.
        public SpectatorFrame Sample(Game game, double drawSeconds, double dt, double sceneSeconds,
            V3 cameraPosition)
        {
            if (!Current(game) || !Scope(game, out var current)) { Retire(); return default; }
            actors.Clear();
            if (policy.Active)
                foreach (var pair in game.Ships)
                {
                    var ship = pair.Value;
                    if (ship == null || pair.Key == game.You || ship.Id != pair.Key
                        || ship.Hidden || !ship.SnapshotFlags.HasValue
                        || (ship.SnapshotFlags.Value & 1) == 0
                        || !game.TryRemotePose(pair.Key, drawSeconds, out var pose)
                        || pose == null || !pose.Alive || ship.Samples.Count == 0
                        || ship.Samples[ship.Samples.Count - 1].ScopeSpawn != ship.ScopeSpawn
                        || ship.AdmissionOrder <= 0 || !DeathSpectatorCameraPolicy.Finite(pose.P)
                        || !DeathSpectatorCameraPolicy.Finite(pose.Q)) continue;
                    string hullKey = ship.Hull;
                    double radius = Radius(hullKey);
                    actors.Add(new SpectatorActor(pair.Key, ship.Team, ship.ScopeGeneration,
                        ship.ScopeWorldEpoch, ship.ScopeMid, ship.ScopeSpawn,
                        ship.Samples[ship.Samples.Count - 1].ScopeSpawn,
                        ship.AdmissionOrder, true, ship.Hidden, true,
                        ship.Name, HullName(hullKey), pose.P, pose.Q, radius));
                }
            return policy.Frame(current, false, true, dt, sceneSeconds,
                hasLastCamera ? lastCamera : cameraPosition, actors);
        }

        // Call after WorldView.Draw's live/freecam camera setup, BEFORE later
        // camera consumers (world labels/audio/postprocessing). Camera positions
        // stay server-space doubles until WorldView.Relative handles origin shift.
        public bool Draw(WorldView view, SpectatorFrame frame, bool freecamActive)
        {
            visibleLabel = null;
            if (view == null || view.FlightCamera == null || !frame.Active || freecamActive
                || !DeathSpectatorCameraPolicy.Finite(frame.Position)) return false;
            var camera = view.FlightCamera;
            var worldPosition = view.Relative(frame.Position);
            if (float.IsNaN(worldPosition.x) || float.IsInfinity(worldPosition.x)
                || float.IsNaN(worldPosition.y) || float.IsInfinity(worldPosition.y)
                || float.IsNaN(worldPosition.z) || float.IsInfinity(worldPosition.z)) return false;
            if (frame.Orbit)
            {
                if (!DeathSpectatorCameraPolicy.Finite(frame.LookAt)) return false;
                var forward = view.Relative(frame.LookAt) - worldPosition;
                if (forward.sqrMagnitude < 1e-8f) return false;
                camera.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            else
            {
                if (!DeathSpectatorCameraPolicy.Finite(frame.Rotation)) return false;
                camera.transform.rotation = WorldView.Rotation(frame.Rotation);
            }
            camera.transform.position = worldPosition;
            if (hasAliveFov) camera.fieldOfView = lastAliveFov;
            lastCamera = frame.Position; hasLastCamera = true;
            visibleLabel = frame.Label;
            return true;
        }

        // Overlay/menu owns UI; the source's #spec is a caption, not a button.
        public void DrawLabel(bool menuOrOverlayOpen, bool ownAlive)
        {
            if (menuOrOverlayOpen || ownAlive || !policy.Active || string.IsNullOrEmpty(visibleLabel)) return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = 16,
                    font = NativeFonts.Get(NativeFonts.Face.ChakraSemiBold)
                };
                label.normal.textColor = new Color(0xf3 / 255f, 0xec / 255f, 0xff / 255f);
            }
            GUI.Label(new Rect(12, Screen.height - 110, Screen.width - 24, 52), visibleLabel, label);
        }
    }
}
