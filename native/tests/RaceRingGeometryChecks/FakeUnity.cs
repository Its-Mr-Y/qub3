using System;
using System.Collections.Generic;

// In-memory Unity surface. The compiled production SourceRaceView, not a copy, drives these ports.
namespace UnityEngine
{
    public class Object
    {
        public bool Released;
        public static implicit operator bool(Object value) => value != null && !value.Released;
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b, float c) { x = a; y = b; z = c; }
        public static Vector3 forward => new Vector3(0, 0, 1);
    }
    public struct Quaternion
    {
        public static Quaternion FromToRotation(Vector3 a, Vector3 b) => new Quaternion();
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float r, float g, float b, float a = 1) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public static class ColorUtility
    {
        public static bool TryParseHtmlString(string color, out Color parsed)
        {
            parsed = new Color(Convert.ToInt32(color.Substring(1, 2), 16) / 255f,
                Convert.ToInt32(color.Substring(3, 2), 16) / 255f,
                Convert.ToInt32(color.Substring(5, 2), 16) / 255f); return true;
        }
    }
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Sin(float x) => (float)Math.Sin(x);
        public static float Cos(float x) => (float)Math.Cos(x);
    }
    public sealed class Mesh : Object
    {
        public string name;
        public Vector3[] vertices;
        public int[] triangles;
        public static readonly List<Mesh> Created = new List<Mesh>();
        public Mesh() { Created.Add(this); }
        public void RecalculateNormals() { }
        public void RecalculateBounds() { }
    }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Vector3 position, localScale;
        public Quaternion rotation;
        public void SetParent(Transform parent, bool worldPositionStays) { }
    }
    public class GameObject : Object
    {
        public readonly string name;
        public readonly Transform transform;
        public MeshFilter Filter;
        public MeshRenderer Renderer;
        public static readonly List<GameObject> Created = new List<GameObject>();
        public bool Active = true;
        public static bool FailRenderer;
        public GameObject(string name)
        {
            this.name = name; transform = new Transform { gameObject = this }; Created.Add(this);
        }
        public T AddComponent<T>() where T : new()
        {
            if (typeof(T) == typeof(MeshRenderer) && FailRenderer) throw new InvalidOperationException("injected component failure");
            var component = new T();
            if (component is MeshFilter f) Filter = f;
            if (component is MeshRenderer r) Renderer = r;
            return component;
        }
        public void SetActive(bool value) { Active = value; }
    }
    public sealed class MeshFilter { public Mesh sharedMesh; }
    public sealed class MeshRenderer { public Material sharedMaterial; }
    public sealed class Shader : Object
    {
        public static bool Fail;
        public static Shader Find(string name) => Fail ? null : new Shader();
    }
    public sealed class Material : Object
    {
        public string name;
        public Color color;
        public Material(Shader shader) { }
    }
}
namespace Qub3.Native
{
    public struct V3
    {
        public double x, y, z;
        public V3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
    }
    public sealed class SourceRace
    {
        public sealed class Gate { public V3 Center, Normal; public double Radius; }
        public sealed class Course { public Gate[] Gates; }
        public bool Running;
        public int Next;
    }
}
namespace Qub3.UnityClient
{
    public static class WorldView
    {
        public static UnityEngine.Vector3 Position(Qub3.Native.V3 v) => new UnityEngine.Vector3((float)v.x, (float)v.y, (float)v.z);
    }
    public static class OwnedUnityResources
    {
        public static readonly Dictionary<UnityEngine.Object, int> Releases = new Dictionary<UnityEngine.Object, int>();
        public static void Release(UnityEngine.Object thing)
        {
            if (thing == null) throw new Exception("null resource released");
            if (!Releases.ContainsKey(thing)) Releases[thing] = 0;
            Releases[thing]++; thing.Released = true;
        }
    }
}
