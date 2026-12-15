// Publishes the private sector reflection cubemap as shader globals so plain Standard-style
// materials (OriginalVertexLit _Standard: landing gear, structures) reflect it like
// scene.environment does in the browser. Intensity 0 (or no cube) fails off silently.
using Qub3.Native;
using UnityEngine;

namespace Qub3.UnityClient
{
    public static class NativeEnvironmentGlobals
    {
        static readonly int CubeId = Shader.PropertyToID("_Qub3EnvCube");
        static readonly int IntensityId = Shader.PropertyToID("_Qub3EnvIntensity");
        public static bool Published { get; private set; }
        public static void Publish(Cubemap cube)
        {
            if (!cube) { Withdraw(); return; }
            Shader.SetGlobalTexture(CubeId, cube);
            Shader.SetGlobalFloat(IntensityId, (float)EnvironmentReflectionPolicy.GlobalIntensity(true));
            Published = true;
        }
        public static void Withdraw()
        {
            Shader.SetGlobalFloat(IntensityId, 0);
            Published = false;
        }
    }
}
