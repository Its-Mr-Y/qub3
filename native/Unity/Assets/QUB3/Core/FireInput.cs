using System;

namespace Qub3.Native
{
    // Input intent only. The server owns fire rate, heat, lock, hit, damage and cooldown.
    public struct FireButtons
    {
        public bool MousePrimary,
            MouseSecondary,
            PadPrimary,
            PadSecondary;
    }

    public struct FireIntent
    {
        public bool Primary,
            Secondary;
        public V3 AimPrimary,
            AimSecondary;

        // Server-aligned browser-history timestamp; not raw local wall time.
        public double ClientMilliseconds;
    }

    public static class CombatAim
    {
        // Browser playerCtl starts BOTH slots at fwdOf(ship); its optional leadPt,
        // pspd and lock assist need target/team/weapon data this native slice lacks.
        // Server cmdAim independently validates the 0.2 radian cone.
        public static V3 Nose(Q4 rotation)
        {
            V3 v = rotation.Normalized.Rotate(new V3(0, 0, -1));
            return Finite(v) && v.Length > .5 ? v.Unit : new V3(0, 0, -1);
        }

        static bool Finite(V3 v) =>
            !double.IsNaN(v.X)
            && !double.IsInfinity(v.X)
            && !double.IsNaN(v.Y)
            && !double.IsInfinity(v.Y)
            && !double.IsNaN(v.Z)
            && !double.IsInfinity(v.Z);

        // Zero means no selected target. Do not infer one from snapshot row 19
        // (that is the OTHER ship's target), or optional actor metadata at row 22.
        public const int NoSelectedTarget = 0;
    }

    public static class FireInput
    {
        // Source defaults: Mouse0/Mouse2 and pad buttons 7/6 (RT/LT).
        // No default keyboard fire binding exists; remapping is not implemented.
        // 'allowed' is the host's same-frame focus/menu/station/risk/readiness/alive gate.
        public static FireIntent Sample(FireButtons b, bool allowed, Q4 orientation, double nowMs)
        {
            bool primary = allowed && (b.MousePrimary || b.PadPrimary);
            bool secondary = allowed && (b.MouseSecondary || b.PadSecondary);
            V3 nose = CombatAim.Nose(orientation);
            return new FireIntent
            {
                Primary = primary,
                Secondary = secondary,
                AimPrimary = nose,
                AimSecondary = nose,
                ClientMilliseconds =
                    !double.IsNaN(nowMs) && !double.IsInfinity(nowMs) && nowMs >= 0 ? nowMs : 0,
            };
        }
    }
}
