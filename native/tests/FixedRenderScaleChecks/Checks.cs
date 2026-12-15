using System;
using System.Collections.Generic;
using System.Reflection;
using Qub3.UnityClient;
using UnityEngine;

static class Checks
{
    sealed class Store : ISettingsStore
    {
        public readonly Dictionary<string, string> Data = new Dictionary<string, string>();
        public string Read(string key) => Data.TryGetValue(key, out string value) ? value : null;
        public void Write(string key, string value) => Data[key] = value;
    }
    static void Need(bool b, string message) { if (!b) throw new Exception(message); }
    static void Eq<T>(T a, T b, string message) => Need(Equals(a, b), message + ": " + a + " vs " + b);
    static void Call(object value, string method)
    {
        value.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(value, null);
    }
    static void Main()
    {
        var store = new Store(); var s = NativeSettings.Load(store);
        Eq(s.RenderScale, 1f, "missing fixed-scale key defaults to one");
        foreach (var (preset, scale) in new[] {
            (NativeGraphicsPreset.Low, .7f), (NativeGraphicsPreset.Medium, .9f),
            (NativeGraphicsPreset.High, 1f), (NativeGraphicsPreset.Ultra, 1f) })
        {
            NativeGraphicsPresets.Apply(s, preset);
            Eq(s.RenderScale, scale, "source preset scale");
            s.Save(store);
            Eq(NativeSettings.Load(store).GraphicsPreset, preset, "source preset persisted");
            Eq(NativeSettings.Load(store).RenderScale, scale, "source scale persisted");
        }
        s.Adjust(81, 1);
        Eq(s.RenderScale, 1.1f, "scale increment");
        Eq(s.GraphicsPreset, NativeGraphicsPreset.Custom, "scale marks custom");
        s.Save(store);
        Eq(NativeSettings.Load(store).RenderScale, 1.1f, "custom scale persisted");
        store.Data[NativeSettings.VisualPrefix + "renderScale"] = "NaN";
        Eq(NativeSettings.Load(store).RenderScale, 1f, "nonfinite persisted scale rejected");
        store.Data[NativeSettings.VisualPrefix + "renderScale"] = "55";
        Eq(NativeSettings.Load(store).RenderScale, 1.5f, "saved scale clamped");
        s.Reset(); Eq(s.RenderScale, 1f, "reset scale");
        Need(NativeRenderScaleSizing.TrySize(1280, 720, .7f, 8192, out int w, out int h) && w == 896 && h == 504, "70% 720p sizing");
        Need(NativeRenderScaleSizing.TrySize(1920, 1080, 1.5f, 8192, out w, out h) && w == 2880 && h == 1620, "150% sizing");
        Need(!NativeRenderScaleSizing.TrySize(3840, 2160, 1.5f, 8192, out _, out _), "oversized GPU target refused");
        Need(!NativeRenderScaleSizing.TrySize(800, 600, float.NaN, 8192, out _, out _), "invalid scale refused");
        var root = new GameObject("test host");
        var app = root.AddComponent<NativeApp>();
        var view = root.AddComponent<WorldView>();
        var cameraObject = new GameObject("borrowed flight camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.cullingMask = 0x123456;
        camera.depth = 3;
        view.FlightCamera = camera;
        var scaleComponent = root.AddComponent<NativeFlightRenderScale>();
        scaleComponent.Bind(view);
        scaleComponent.SetRequested(.7f);
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active && scaleComponent.TargetWidth == 896 && scaleComponent.TargetHeight == 504, "actual attached scale target created");
        Need(camera.targetTexture == null, "original full-window projection before render");
        Eq(camera.cullingMask, 0x123456, "borrowed camera culling unchanged");
        var capture = cameraObject.GetComponent<NativeFlightScaleCapture>();
        Call(capture, "OnPreCull");
        Need(camera.targetTexture != null && camera.targetTexture.width == 896, "original camera 3D targets scaled RT");
        scaleComponent.Present(null);
        Need(camera.targetTexture == null && Graphics.LastSource.width == 896, "native-window presentation restores projection");
        Call(capture, "OnPreCull");
        Call(capture, "OnDisable");
        Need(camera.targetTexture == null, "capture interruption restores borrowed camera without discarding preference");
        Screen.width = 1600;
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active && scaleComponent.TargetWidth == 1120, "resize reallocates bound target");
        // A missed render must restore the borrowed source, report failure and
        // remain disabled until a new explicit scale choice (not a silent retry).
        var currentCapture = cameraObject.GetComponent<NativeFlightScaleCapture>();
        Call(currentCapture, "OnPreCull");
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && camera.targetTexture == null
            && scaleComponent.Status.Contains("presentation skipped"), "skipped display fails closed");
        scaleComponent.SetRequested(.8f);
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active && scaleComponent.TargetWidth == 1280, "explicit new choice reenables scale");
        app.MenuOpenForSocial = true;
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && camera.targetTexture == null, "pause/menu releases owned targets");
        app.MenuOpenForSocial = false;
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active && scaleComponent.TargetWidth == 1280, "resume retains requested scale");
        QualitySettings.antiAliasing = 4;
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && scaleComponent.Status.Contains("MSAA"), "MSAA incompatible path fails closed");
        QualitySettings.antiAliasing = 8;
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && scaleComponent.Status.Contains("MSAA"), "8x MSAA incompatible path fails closed");
        QualitySettings.antiAliasing = 0;
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active, "MSAA release restores fixed-scale option");
        var replacement = new GameObject("replacement flight camera").AddComponent<Camera>();
        view.FlightCamera = replacement;
        Call(scaleComponent, "LateUpdate");
        Need(scaleComponent.Active && camera.targetTexture == null && replacement.targetTexture == null,
            "camera replacement retires old target and binds new owner");
        Eq(NativeFlightRenderScale.ConfiguredStatus(.8f, replacement).Contains("1280 x 576"), true,
            "menu reports configured dimensions honestly");
        // A foreign render-target owner is never displaced.
        var externalTarget = new RenderTexture(32, 32, 24, RenderTextureFormat.ARGB32);
        replacement.targetTexture = externalTarget;
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && replacement.targetTexture == externalTarget
            && scaleComponent.Status.Contains("another owner"), "foreign camera RT preserved");
        replacement.targetTexture = null;
        scaleComponent.SetRequested(1f);
        Call(scaleComponent, "LateUpdate");
        Need(!scaleComponent.Active && replacement.targetTexture == null,
            "default1 restores source camera and frees target");
        Console.WriteLine("fixed scale offline model/sizing and borrowed camera lifecycle: PASS (no player/GPU)");
    }
}
