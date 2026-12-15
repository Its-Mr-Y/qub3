using Qub3.Native;
using UnityEngine;
namespace Qub3.UnityClient {
    public sealed class WorldView { public Vector3 Relative(V3 p) => new Vector3((float)p.X,(float)p.Y,(float)-p.Z); }
    public static class OwnedUnityResources { public static void Release(Object o) { } }
}
