// Offline C# only: deterministic stand-ins for sizing/lifecycle logic, NOT GPU pixels.
using System;
using System.Collections.Generic;
using System.Reflection;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) => value != null && !value.destroyed;
        public static bool operator ==(Object a, Object b) => ReferenceEquals(a, b);
        public static bool operator !=(Object a, Object b) => !ReferenceEquals(a, b);
        public override bool Equals(object obj) => ReferenceEquals(this, obj);
        public override int GetHashCode() => base.GetHashCode();
    }
    public class GameObject : Object
    {
        public readonly string name;
        readonly List<MonoBehaviour> components = new List<MonoBehaviour>();
        public GameObject(string name) => this.name = name;
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var component = new T { gameObject = this };
            components.Add(component);
            component.GetType().GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(component, null);
            return component;
        }
        public T GetComponent<T>() where T : MonoBehaviour
        {
            foreach (var component in components) if (component is T t && !t.destroyed) return t;
            return null;
        }
    }
    public class MonoBehaviour : Object
    {
        public GameObject gameObject;
        public bool enabled = true;
        public T GetComponent<T>() where T : MonoBehaviour => gameObject.GetComponent<T>();
        public static void Destroy(Object o) { if (o != null) o.destroyed = true; }
    }
    public enum CameraClearFlags { SolidColor, Skybox }
    public enum RenderTextureFormat { ARGB32 }
    public enum FilterMode { Bilinear }
    public enum TextureWrapMode { Clamp }
    public struct Color { public static Color black => new Color(); }
    public struct Rect
    {
        public int x, y, width, height;
        public Rect(int x, int y, int width, int height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public static bool operator ==(Rect a, Rect b) => a.x == b.x && a.y == b.y && a.width == b.width && a.height == b.height;
        public static bool operator !=(Rect a, Rect b) => !(a == b);
        public override bool Equals(object o) => o is Rect b && this == b;
        public override int GetHashCode() => HashCode.Combine(x, y, width, height);
    }
    public class RenderTexture : Object
    {
        public readonly int width, height, depth;
        public readonly RenderTextureFormat format;
        public string name;
        public int antiAliasing;
        public FilterMode filterMode;
        public TextureWrapMode wrapMode;
        public bool useMipMap, autoGenerateMips;
        bool created;
        public RenderTexture(int w, int h, int d, RenderTextureFormat f) { width = w; height = h; depth = d; format = f; }
        public bool Create() { created = true; return true; }
        public bool IsCreated() => created;
        public void Release() => created = false;
    }
    public class Camera : MonoBehaviour
    {
        public RenderTexture targetTexture;
        public float depth;
        public bool allowMSAA = true, allowHDR;
        public int cullingMask;
        public CameraClearFlags clearFlags;
        public Color backgroundColor;
        public Rect rect = new Rect(0, 0, 1, 1);
        public bool isActiveAndEnabled => enabled && !destroyed;
    }
    public static class Graphics
    {
        public static RenderTexture LastSource, LastDestination;
        public static void Blit(RenderTexture source, RenderTexture destination)
        { LastSource = source; LastDestination = destination; }
    }
    public static class Screen { public static int width = 1280, height = 720; }
    public static class QualitySettings { public static int antiAliasing = 0; }
    public static class SystemInfo
    {
        public static bool supportsImageEffects = true;
        public static int maxTextureSize = 8192;
        public static bool SupportsRenderTextureFormat(RenderTextureFormat f) => true;
    }
    public static class Mathf { public static float Abs(float n) => Math.Abs(n); }
    public static class Time { public static float unscaledDeltaTime = 1f / 60f; }
}
namespace Qub3.UnityClient
{
    public class FlightGame { public bool Playing = true; }
    public class NativeApp : UnityEngine.MonoBehaviour
    {
        public FlightGame CurrentGame = new FlightGame();
        public bool MenuOpenForSocial, SettingsOpen;
    }
    public class WorldView : UnityEngine.MonoBehaviour { public UnityEngine.Camera FlightCamera; }
}
