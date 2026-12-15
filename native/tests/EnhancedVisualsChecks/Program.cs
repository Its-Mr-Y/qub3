// Focused check: native finish/environment constants match the browser's public/_visuals.js,
// and the reflection hook is present in the shader and published by the runtime.
using System;
using System.IO;
using System.Text.RegularExpressions;
using Qub3.Native;

static class EnhancedVisualsChecks
{
    static void Need(bool ok, string why) { if (!ok) throw new Exception("FAIL: " + why); }
    static string Find(string rel)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, rel))) return Path.Combine(d.FullName, rel);
        throw new Exception("missing " + rel);
    }
    static void Main()
    {
        string js = File.ReadAllText(Find("public/_visuals.js"));
        string shader = File.ReadAllText(Find("native/Unity/Assets/Resources/Shaders/VoxelLit.shader"));
        string finder = File.ReadAllText(Find("native/Unity/Assets/QUB3/Runtime/NativeFinishEnvironment.cs"));
        // Browser panels, in order, against native.
        var m = Regex.Matches(js, @"panel\((\d+), (\d+), \[(-?\d+), (-?\d+), (-?\d+)\], (?:0x([0-9a-f]{6})|tint), ([\d.]+)\)");
        Need(m.Count == 6, "browser has 6 panels, saw " + m.Count);
        var panels = OriginalFinishSurfacePolicy.Panels("hub");
        for (int i = 0; i < 6; i++)
        {
            var g = m[i].Groups;
            var p = panels[i];
            Need(p.Width == double.Parse(g[1].Value) && p.Height == double.Parse(g[2].Value), "panel size " + i);
            Need(p.X == double.Parse(g[3].Value) && p.Y == double.Parse(g[4].Value) && p.Z == double.Parse(g[5].Value), "panel pos " + i);
            Need(Math.Abs(p.Intensity - double.Parse(g[7].Value, System.Globalization.CultureInfo.InvariantCulture)) < 1e-9, "panel intensity " + i);
            if (g[6].Success) Need(string.Equals(p.Color, "#" + g[6].Value, StringComparison.OrdinalIgnoreCase), "panel colour " + i);
        }
        foreach (var (name, hex) in new[] { ("hub", "749eae"), ("haven", "709b87"), ("drift", "b08a61"), ("rim", "985457") })
            Need(js.Contains(name + ": 0x" + hex) && OriginalFinishSurfacePolicy.Tint(name) == "#" + hex, "tint " + name);
        Need(OriginalFinishSurfacePolicy.Tint("arena") == "#7e91a5" && js.Contains("0x7e91a5"), "default tint");
        Need(js.Contains("scene.environmentIntensity = 0.65") && OriginalFinishSurfacePolicy.SceneEnvironmentIntensity == .65, "scene env intensity");
        var b = OriginalFinishSurfacePolicy.Body;
        Need(js.Contains("metalness: 0.16") && js.Contains("clearcoat: 0.32") && b.Metalness == .16 && b.Clearcoat == .32 && b.Environment == .85, "body material");
        Need(js.Contains("envMapIntensity: 1.65") && OriginalFinishSurfacePolicy.Steel.Environment == 1.65, "steel material");
        // Reflection globals.
        Need(EnvironmentReflectionPolicy.GlobalIntensity(false) == 0, "off when not enhanced");
        Need(Math.Abs(EnvironmentReflectionPolicy.GlobalIntensity(true) - .65) < 1e-9, "on at 0.65");
        Need(shader.Contains("_Qub3EnvCube") && shader.Contains("_Qub3EnvIntensity>0"), "VoxelLit reflection hook");
        Need(finder.Contains("NativeEnvironmentGlobals.Publish") && finder.Contains("NativeEnvironmentGlobals.Withdraw"), "publish/withdraw wired");
        Console.WriteLine("EnhancedVisualsChecks OK");
    }
}
