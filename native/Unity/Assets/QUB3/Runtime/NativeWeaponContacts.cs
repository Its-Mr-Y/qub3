// The host owns admitted typed contact events and the visual clock; this view never
// reads raw combat wire rows, tests hits, or mutates the authoritative world.
using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    public sealed class NativeWeaponContacts : IDisposable
    {
        readonly WeaponContactPresentation model;
        readonly Matrix4x4[] sparkMatrices = new Matrix4x4[WeaponContactPresentation.SparkCapacity];
        readonly Vector4[] sparkColors = new Vector4[WeaponContactPresentation.SparkCapacity];
        Material glow; // the browser's radial GLOW sprite
        readonly MaterialPropertyBlock sparkProperties = new MaterialPropertyBlock();
        readonly MaterialPropertyBlock flashProperties = new MaterialPropertyBlock();
        Mesh cube, quad;
        Material material;
        bool disposed;

        public NativeWeaponContacts(WeaponContactPresentation source)
        {
            model = source ?? throw new ArgumentNullException(nameof(source));
            Shader shader = Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing QUB3/CombatAdditive shader");
            try
            {
                material = new Material(shader) { name = "QUB3 contact additive", enableInstancing = true };
                cube = new Mesh { name = "QUB3 contact spark" };
                cube.vertices = new[] { new Vector3(-.5f, -.5f, -.5f), new Vector3(.5f, -.5f, -.5f),
                    new Vector3(.5f, .5f, -.5f), new Vector3(-.5f, .5f, -.5f),
                    new Vector3(-.5f, -.5f, .5f), new Vector3(.5f, -.5f, .5f),
                    new Vector3(.5f, .5f, .5f), new Vector3(-.5f, .5f, .5f) };
                cube.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 5, 6, 4, 6, 7,
                    0, 1, 5, 0, 5, 4, 3, 7, 6, 3, 6, 2,
                    1, 2, 6, 1, 6, 5, 0, 4, 7, 0, 7, 3 };
                cube.RecalculateNormals();
                quad = new Mesh { name = "QUB3 contact flash" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                    new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
                quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
                quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                quad.RecalculateNormals();
                Shader radial = Resources.Load<Shader>("ShipFxAdditive");
                if (!radial) throw new InvalidOperationException("Missing QUB3/ShipFxAdditive shader");
                glow = new Material(radial) { name = "QUB3 contact glow" };
                glow.SetFloat("_Radial", 1);
            }
            catch { Dispose(); throw; }
        }
        static Vector4 Tint(int color, float fade) => new Vector4(
            ((color >> 16) & 255) / 255f * fade,
            ((color >> 8) & 255) / 255f * fade,
            (color & 255) / 255f * fade, 1);
        public void Draw(double now, Quaternion cameraRotation, WorldView view)
        {
            if (disposed || view == null || double.IsNaN(now) || double.IsInfinity(now)) return;
            int n = 0;
            for (int i = 0; i < model.SparkCount; i++)
            {
                var s = model.GetSpark(i);
                double age = now - s.Born, remaining = 1 - age / s.Life;
                if (age < 0 || remaining <= 0) continue;
                // Analytic damped motion; no simulation of combat contact or damage.
                double travel = s.Drag > 0 ? (1 - Math.Exp(-s.Drag * age)) / s.Drag : age;
                V3 pos = s.Position + s.Velocity * travel;
                if (!double.IsFinite(pos.X) || !double.IsFinite(pos.Y) || !double.IsFinite(pos.Z)) continue;
                float scale = (float)(s.Size * Math.Min(1, remaining * 1.6));
                sparkMatrices[n] = Matrix4x4.TRS(view.Relative(pos),
                    Quaternion.Euler((float)(age * s.Ax * Mathf.Rad2Deg),
                        (float)(age * s.Ay * Mathf.Rad2Deg), 0), Vector3.one * scale);
                sparkColors[n++] = Tint(s.Color, 1);
            }
            if (n > 0)
            {
                sparkProperties.SetVectorArray("_Tint", sparkColors);
                Graphics.DrawMeshInstanced(cube, 0, material, sparkMatrices, n, sparkProperties,
                    ShadowCastingMode.Off, false, 0, null, LightProbeUsage.Off);
            }
            for (int i = 0; i < model.FlashCount; i++)
            {
                var f = model.GetFlash(i);
                double age = now - f.Born;
                if (age < 0 || age >= f.Life) continue;
                flashProperties.SetVector("_Tint", Tint(f.Color, (float)(1 - age / f.Life)));
                Graphics.DrawMesh(quad, Matrix4x4.TRS(view.Relative(f.Position), cameraRotation,
                    Vector3.one * (float)(f.Size * (1 + age / f.Life * .3))), glow, 0, null, 0,
                    flashProperties, ShadowCastingMode.Off, false);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            OwnedUnityResources.Release(cube);
            OwnedUnityResources.Release(quad);
            OwnedUnityResources.Release(material);
            if (glow) OwnedUnityResources.Release(glow);
            glow = null;
            cube = quad = null;
            material = null;
        }
    }
}
