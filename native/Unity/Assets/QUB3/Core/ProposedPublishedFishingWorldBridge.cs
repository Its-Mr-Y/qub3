// OUTPUT ONLY. Observational witness composition, no Game/Host/authority integration.
using System;
namespace Qub3.Native.ProposedFishingRope
{
    /// <summary>
    /// Same-thread capture using accepted strict declaration and BOTH observational
    /// writer witnesses. Caller still establishes actual current owner World/reference,
    /// connection generation and other admission scope. Not a durable scene lease.
    /// Public metadata edit+undo outside approved writers remains undetectable.
    /// </summary>
    public static class ProposedPublishedFishingWorldBridge
    {
        public static bool TryCapture(World world, Func<bool> callerOwnerScopeCurrent,
            out FishingWorldRockCapture capture, out WorldRockFailure failure)
        {
            // Preserve frozen precise missing-world/missing-caller failure ordering.
            if (world == null || callerOwnerScopeCurrent == null)
                return ProposedFishingWorldRockBridge.TryCapture(world, -1,
                    callerOwnerScopeCurrent, out capture, out failure);
            object worldWitness = world.ChangeWitness;
            object editsWitness = world.Edits.ChangeWitness;
            int declaredBodies = world.DeclaredBodyCount;
            // Invoke external guard FIRST, then compare witnesses. Even an unsupported
            // reentrant writer inside that guard cannot pass using pre-callback tokens.
            return ProposedFishingWorldRockBridge.TryCapture(world, declaredBodies,
                () => callerOwnerScopeCurrent()
                    && worldWitness != null && editsWitness != null
                    && ReferenceEquals(world.ChangeWitness, worldWitness)
                    && ReferenceEquals(world.Edits.ChangeWitness, editsWitness),
                out capture, out failure);
        }
    }
}
