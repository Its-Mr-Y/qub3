using Newtonsoft.Json.Linq;
using UnityEngine;
namespace Qub3.UnityClient {
    // Compile-only host surfaces; no Unity player, Editor or runtime path is exercised.
    public sealed class WorldView { public Vector3 Relative(Qub3.Native.V3 v) => new Vector3((float)v.X, (float)v.Y, -(float)v.Z); }
    public static class OriginalArt {
        public static JObject Catalog => throw new System.NotSupportedException();
        public static Color ColorOf(string x) => throw new System.NotSupportedException();
        public static uint Hash(int x,int y,int z) => unchecked((uint)((x*73856093)^(y*19349663)^(z*83492791)));
    }
    public static class OwnedUnityResources { public static void Release(Object resource) {} }
}
