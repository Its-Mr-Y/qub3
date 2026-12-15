using UnityEngine;
namespace Qub3.UnityClient
{
    public static class OriginalArt
    {
        public static Material Lit;
        public static Newtonsoft.Json.Linq.JObject Catalog;
    }
    public static class OwnedUnityResources { public static void Release(Object obj) { } }
}
namespace Qub3.Native
{
    public struct V3
    {
        public double X,Y,Z;
        public V3(double x,double y,double z){X=x;Y=y;Z=z;}
        public static V3 operator +(V3 a,V3 b)=>new V3(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V3 operator /(V3 a,double b)=>new V3(a.X/b,a.Y/b,a.Z/b);
    }
}
