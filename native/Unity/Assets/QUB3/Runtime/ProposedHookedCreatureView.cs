using System;
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    // OUTPUT-ONLY integration proposal. No Update, scene clock, wire parser or Host hook.
    // One owner per original-equivalent local tether group. Caller admits actual current
    // world/generation/MID/spawn/root identity, retires before enclosing dead/root cleanup,
    // and calls TickKnown AFTER bob movement but BEFORE route/hidden/distance visibility.
    public sealed class ProposedHookedCreatureView : IDisposable, IHookedCreatureResources
    {
        readonly Transform lineRoot;
        readonly Func<bool> ownerIsCurrent;
        readonly HookedCreatureState state = new HookedCreatureState();
        GameObject instance;
        bool retired;
        public bool IsRetired => retired;

        public ProposedHookedCreatureView(Transform originalEquivalentLineRoot, Func<bool> currentOwnerScope)
        {
            if (!originalEquivalentLineRoot) throw new ArgumentNullException(nameof(originalEquivalentLineRoot));
            lineRoot = originalEquivalentLineRoot;
            ownerIsCurrent = currentOwnerScope ?? throw new ArgumentNullException(nameof(currentOwnerScope));
        }

        // Unknown/missing frame is NOT a remote/non-reel fact: caller must not call this.
        // Known finite bounded data only. Negative/zero dt are not silently clamped.
        public HookedCreaturePose? TickKnown(HookedCreatureKnownFrame frame, double dt)
        {
            if (!Current()) return null;
            if (frame.IsLocal && frame.Phase == HookedCreaturePhase.Reel &&
                HookedCreatureCatalog.TryGet(frame.SpeciesId, out _) &&
                !HookedCreatureUnityPose.FitsUnityPosition(frame.BobPosition))
                throw new ArgumentOutOfRangeException(nameof(frame), "Source bob must fit a Unity-float local position.");
            var pose = state.Tick(frame, dt, this);
            if (!pose.HasValue) return null;
            var p = HookedCreatureUnityPose.FromSource(pose.Value);
            // Source double math is rounded only at the genuine Unity transform boundary.
            instance.transform.localPosition = new Vector3((float)p.LocalPosition.X, (float)p.LocalPosition.Y, (float)p.LocalPosition.Z);
            var q = p.LocalOrientation;
            instance.transform.localRotation = new Quaternion((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
            instance.transform.localScale = Vector3.one * (float)p.UniformScale;
            return pose;
        }

        bool Current()
        {
            if (retired) return false;
            if (!lineRoot || !ownerIsCurrent() || (state.HasCreature && !instance))
            { Retire(); return false; }
            return true;
        }

        bool IHookedCreatureResources.TryCreate(string id, double sourceScale)
        {
            if (!Current()) return false;
            if (instance) throw new InvalidOperationException("Replacement must clear old creature first.");
            // Actual factory, not inferred availability from species/catalog membership.
            // Factory exceptions propagate; its existing cleanup/lifetime contract owns them.
            instance = CreatureArt.Spawn(id, lineRoot);
            return instance;
        }

        void IHookedCreatureResources.Clear() => ClearInstance();
        void ClearInstance()
        {
            var old = instance;
            instance = null;
            if (!old) return; // Already destroyed roots are not released twice.
            // Detach/deactivate NOW, including deferred Destroy during Play mode.
            old.SetActive(false);
            old.transform.SetParent(null, false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(old);
            else UnityEngine.Object.DestroyImmediate(old);
            // CreatureArtInstance.OnDestroy releases exactly its existing cache retain.
            // Never Destroy sharedMesh/sharedMaterial, call ClearInactive, or detach that owner.
        }

        public void Retire()
        {
            if (retired) return;
            retired = true;
            state.Retire(this);
        }
        public void Dispose() => Retire();
    }
}
