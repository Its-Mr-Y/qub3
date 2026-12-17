using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Presentation of authoritative replicated actors only. No worldPose, spawning, AI or combat.
    // The caller supplies the ordinary hull renderer explicitly: baseline OriginalArt.Ship hard-codes
    // ally colors, so silently using it for enemies would not reproduce browser teamCol(s).
    public sealed class SectorActorVisual : MonoBehaviour
    {
        // Observed world velocity (browser debris inherits s.vel*0.6); smoothed from frame motion.
        Vector3 lastWorldPos, observedVelocity; bool haveLast;
        void LateUpdate()
        {
            float dt = Time.deltaTime; var p = transform.position;
            if (haveLast && dt > 1e-4f) observedVelocity = Vector3.Lerp(observedVelocity, (p - lastWorldPos) / dt, .5f);
            lastWorldPos = p; haveLast = true;
        }
        // Observe the actual drawn orientation (including interpolated remote
        // ships); never feed presentation back to the predictor or network. Sample
        // in local axes and discard remesh, reappearance and correction impulses.
        GameObject posedModel;
        Quaternion lastRotation;
        Vector2 lean;
        bool trackingPilot;
        void OnDisable() => trackingPilot = false;

        public void PresentPilot(string look, bool motion, float dt)
        {
            if (!Model || Capital) return;
            PilotArt.Apply(Model, look);
            var q = transform.rotation;
            bool smooth = motion && trackingPilot && Model == posedModel && dt > 0f && dt <= .12f;
            if (smooth)
            {
                var delta = Quaternion.Inverse(lastRotation) * q;
                // Quaternion and its negative represent the same pose. For small
                // deltas, 2*xyz is the rotation vector in radians.
                float rate = Mathf.Sign(delta.w) * 2f / dt;
                if (Mathf.Abs(delta.w) < .98f) lean = default;
                else
                {
                    var turn = new Vector2(delta.x, delta.z - .5f * delta.y) * (rate * .55f);
                    lean = Vector2.Lerp(lean, Vector2.ClampMagnitude(turn, 1), 1f - Mathf.Exp(-11 * dt));
                }
            }
            else lean = default;
            PilotArt.Pose(Model, lean.x, lean.y);
            posedModel = Model;
            lastRotation = q;
            trackingPilot = motion && gameObject.activeInHierarchy;
        }

        public delegate GameObject HullFactory(
            JObject loadout, int stage, Color teamColor, string livery, Transform parent
        );

        public GameObject Model { get; private set; }
        public LandingGear Gear { get; private set; }
        public string NpcKind { get; private set; }
        public string DisplayName { get; private set; }
        public string Livery { get; private set; }
        public Color LabelColor { get; private set; }
        public string GeometryKey { get; private set; }
        public int Stage { get; private set; } = -1;
        string stageHull;
        public bool Capital => IsCapital(NpcKind);

        // shared.js worldStats(), NOT hull, radius, name, human flag or a local NPC guess.
        public static bool IsCapital(string npcKind) =>
            npcKind == "guardian" || npcKind == "dreadnought";

        public static Color TeamColor(int actorTeam, int viewerTeam) =>
            OriginalArt.ColorOf(actorTeam == viewerTeam ? "#3ee8d2" : "#ff5a4c");

        // Sector capital markers in _partB.js use kind; ordinary ship colors use teamCol(s).
        public static Color MarkerColor(string npcKind, Color teamColor) =>
            IsCapital(npcKind)
                ? OriginalArt.ColorOf(npcKind == "dreadnought" ? "#ff5a4c" : "#3ee8d2")
                : teamColor;

        // _partB.js uses strict fraction thresholds: exactly 75%, 50%, 25% stay in
        // the less-damaged stage. Integer (1-f)*4 gives different boundary results.
        public static int DamageStage(int hp, double hpMax)
        {
            if (hpMax <= 0)
                return 0; // unknown health: do not invent damage
            double fraction = (double)hp / hpMax;
            return fraction < .25 ? 3 : fraction < .5 ? 2 : fraction < .75 ? 1 : 0;
        }

        public static string ConfigurationKey(
            string npcKind, JObject loadout, int stage, Color teamColor, string livery
        )
        {
            // buildCapital ignores loadout, livery and hull damage, and has fixed source colors.
            if (IsCapital(npcKind))
                return "capital/" + npcKind;
            if (loadout == null || string.IsNullOrEmpty((string)loadout["hull"]))
                throw new ArgumentException("Replicated actor requires its authoritative loadout", nameof(loadout));
            if (stage < 0 || stage > 3)
                throw new ArgumentOutOfRangeException(nameof(stage));
            // Structured encoding avoids delimiter collisions in loadout/livery strings.
            return new JArray(
                "hull", loadout.ToString(Formatting.None), stage, teamColor.r, teamColor.g, teamColor.b, livery ?? ""
            ).ToString(Formatting.None);
        }

        public static SectorActorVisual Create(
            string npcKind, string displayName, JObject loadout, int stage,
            Color teamColor, string livery, Transform parent, HullFactory hullFactory
        )
        {
            var root = new GameObject();
            root.transform.SetParent(parent, false);
            var actor = root.AddComponent<SectorActorVisual>();
            try
            {
                actor.Configure(npcKind, displayName, loadout, stage, teamColor, livery, hullFactory);
                return actor;
            }
            catch
            {
                OwnedUnityResources.Release(root);
                throw;
            }
        }

        // Returns true only when geometry changed. Names/marker colors update without remeshing.
        // Model replacement never changes the root's authoritative pose or alive visibility.
        public bool Configure(
            string npcKind, string displayName, JObject loadout, int stage,
            Color teamColor, string livery, HullFactory hullFactory
        )
        {
            string key = ConfigurationKey(npcKind, loadout, stage, teamColor, livery);
            bool changed = !Model || GeometryKey != key;
            if (changed)
            {
                GameObject next = null;
                LandingGear nextGear = null;
                try
                {
                    if (IsCapital(npcKind))
                    {
                        next = OriginalArt.Spawn(npcKind, transform);
                        // Source buildCapital returns an unscaled group: never fit to hull/st.r.
                        next.transform.localPosition = Vector3.zero;
                        next.transform.localRotation = Quaternion.identity;
                        next.transform.localScale = Vector3.one;
                    }
                    else
                    {
                        if (hullFactory == null)
                            throw new ArgumentNullException(nameof(hullFactory), "A color-aware source hull renderer is required");
                        next = hullFactory(loadout, stage, teamColor, livery ?? "", transform);
                        if (!next || next.transform.parent != transform)
                            throw new InvalidOperationException("Hull factory must return a new child of the actor root");
                        nextGear = LandingGear.Build(next, loadout, stage);
                        if (Gear && Gear.Extension > .01f) nextGear.SnapExtension(Gear.Extension);
                    }
                }
                catch
                {
                    if (next && next.transform.parent == transform)
                        OwnedUnityResources.Release(next);
                    throw;
                }
                // Browser remesh(): newly cut hull voxels fly off when the damage stage rises.
                string hullName = loadout == null ? null : (string)loadout["hull"];
                if (Model && !IsCapital(npcKind) && Stage >= 0 && stage > Stage && hullName == stageHull)
                    NativeNpcDamageDebris.Burst(next.transform, transform.parent, loadout, Stage, stage, observedVelocity * .6f);
                stageHull = hullName;
                Stage = IsCapital(npcKind) ? -1 : stage;
                if (Model)
                {
                    // Destroy is deferred in play mode; hide the replaced model immediately.
                    Model.SetActive(false);
                    OwnedUnityResources.Release(Model);
                }
                Model = next;
                Gear = nextGear;
                GeometryKey = key;
            }
            NpcKind = npcKind;
            DisplayName = displayName ?? "";
            Livery = livery ?? "";
            LabelColor = MarkerColor(npcKind, teamColor);
            gameObject.name = DisplayName; // preserve server name; UI must render it as text
            return changed;
        }

        // Cached Spawn/Ship clones share meshes/materials with OriginalArt.Templates.
        // Do not add OwnedUnityResources or destroy shared resources here. Destroying this
        // GameObject removes only its hierarchy, just as browser disposeMesh retains geometry.
        // Capital exhaust sprites, thr/boost flicker, trails, shimmer, mounts and livery animation
        // are not ported here. No fake substitute animation is presented as source parity.
    }
}
