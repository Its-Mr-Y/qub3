using System;

namespace Qub3.Native
{
    // Pure, independently testable source -> Unity LOCAL transform boundary.
    // Existing CreatureArt geometry has already reflected z and triangle winding.
    // Parent must be the corresponding line-group transform in that same reflected frame.
    public readonly struct HookedCreatureUnityPose
    {
        public V3 LocalPosition { get; }
        public Q4 LocalOrientation { get; }
        public double UniformScale { get; }
        HookedCreatureUnityPose(V3 p, Q4 q, double scale)
        { LocalPosition = p; LocalOrientation = q; UniformScale = scale; }

        public static bool FitsUnityPosition(V3 p) => Floatable(p.X) && Floatable(p.Y) && Floatable(p.Z);
        static bool Floatable(double x) => !double.IsNaN(x) && !double.IsInfinity(x) && Math.Abs(x) <= float.MaxValue;

        public static HookedCreatureUnityPose FromSource(HookedCreaturePose pose)
        {
            var p = pose.Position;
            var q = pose.SourceOrientation;
            if (!FitsUnityPosition(p) || !Floatable(pose.Scale) || pose.Scale <= 0 ||
                !Floatable(q.X) || !Floatable(q.Y) || !Floatable(q.Z) || !Floatable(q.W))
                throw new ArgumentOutOfRangeException(nameof(pose), "Finite Unity-float transform required.");
            // H R H, H=diag(1,1,-1). NOT Quaternion.Euler: Unity uses a different Euler order.
            return new HookedCreatureUnityPose(new V3(p.X, p.Y, -p.Z),
                new Q4(-q.X, -q.Y, q.Z, q.W), pose.Scale);
        }
    }
}
