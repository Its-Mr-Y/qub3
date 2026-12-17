// Compile-only stand-ins for existing shared runtime (OriginalArt.Ship and ShipLiveryView
// signatures taken from reviewed sources). No Unity player, Editor, fixtures or renderer run.
using System;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace Qub3.UnityClient {
    public static class OwnedUnityResources { public static void Release(UnityEngine.Object o) {} }
    public static class PilotArt { public static void Apply(GameObject model,string look) {} }
    public static class OriginalArt {
        public static JObject Catalog => null;
        public static Color ColorOf(string hex) => default;
        public static GameObject Ship(JObject lo,int stage,Transform parent,Color team) => null;
    }
    public sealed class ShipLiveryView : IDisposable {
        public bool Apply(GameObject model,JObject lo,string id) => false;
        public void Dispose() {}
    }
}
// Only source shape; compiled Unity runtime uses the real pinned generated catalog.
namespace Qub3.Native {
    public struct V3 { public double X,Y,Z; public V3(double x,double y,double z) { X=x;Y=y;Z=z; } }
    public struct Q4 { public static Q4 Identity => default; }
}
namespace Qub3.Native.ProposedFishing {
    public static class FishingMountCatalog {
        public static Qub3.Native.V3 Anchor(string hull,string skin,string winch,
            Qub3.Native.V3 pos,Qub3.Native.Q4 orientation) => default;
    }
}
