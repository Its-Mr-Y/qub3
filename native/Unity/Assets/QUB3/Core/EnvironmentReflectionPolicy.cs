// Source _visuals.js: visualSync sets scene.environment (sector map) at environmentIntensity 0.65.
// Every MeshStandard/Physical material then reflects it scaled by its own envMapIntensity
// (three.js default 1 for plain MeshStandardMaterial such as landing gear).
namespace Qub3.Native
{
    public static class EnvironmentReflectionPolicy
    {
        public const double StandardMaterialEnvMapIntensity = 1.0;
        public const double MaxRoughnessMip = 4.0;
        public static double GlobalIntensity(bool enhancedAndPublished) =>
            enhancedAndPublished
                ? OriginalFinishSurfacePolicy.SceneEnvironmentIntensity * StandardMaterialEnvMapIntensity
                : 0;
    }
}
