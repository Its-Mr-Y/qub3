using UnityEngine;
namespace Qub3.UnityClient {
    // Compile-only host surface; no Unity Editor, player or actual runtime API is invoked.
    public sealed class WorldView {
        public Camera FlightCamera;
        public Vector3 Relative(Qub3.Native.V3 p) => new Vector3((float)p.X,(float)p.Y,-(float)p.Z);
    }
    public static class OwnedUnityResources { public static void Release(Object resource) {} }
}
