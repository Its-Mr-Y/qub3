using System;
using Qub3.Native;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Standalone owned effect; host integration must explicitly Bind, Emit, Draw and Retire.
    // Does not inspect Game, modify lines, call audio or send a command.
    public sealed class NativeFishingEventParticles : IDisposable
    {
        const int Capacity = FishingEventParticlePolicy.Capacity;
        struct Particle
        {
            public V3 Position, Velocity;
            public double Life, Max, Size, Drag, Ax, Ay;
            public int Color;
        }
        readonly Particle[] particles = new Particle[Capacity];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly FishingEventParticlePolicy policy = new FishingEventParticlePolicy();
        Material material;
        Mesh cube;
        int count;
        bool disposed;
        public int ActiveCount => count;
        public FishingEventParticlePolicy Policy => policy;
        public NativeFishingEventParticles()
        {
            // Existing instanced tint shader; if missing, fail rather than render white catches.
            var shader = Resources.Load<Shader>("FishingOpaqueTint");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing particle tint shader");
            try
            {
                // Non-instanced DrawMesh avoids stripped INSTANCING_ON variants in player builds.
                material = new Material(shader) { name = "Fishing event cubes", enableInstancing = false };
                cube = MakeCube();
            }
            catch { Dispose(); throw; }
        }
        static Mesh MakeCube()
        {
            var mesh = new Mesh { name = "Fishing source unit cubes" };
            mesh.vertices = new[] { new Vector3(-.5f,-.5f,-.5f), new Vector3(.5f,-.5f,-.5f),
                new Vector3(.5f,.5f,-.5f), new Vector3(-.5f,.5f,-.5f),
                new Vector3(-.5f,-.5f,.5f), new Vector3(.5f,-.5f,.5f),
                new Vector3(.5f,.5f,.5f), new Vector3(-.5f,.5f,.5f) };
            mesh.triangles = new[] {0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,
                1,2,6,1,6,5,2,3,7,2,7,6,3,0,4,3,4,7};
            return mesh;
        }
        public void Bind(FishingEventParticlePolicy.Scope scope)
        {
            if (disposed) return;
            if (!policy.IsBoundTo(scope)) count = 0;
            policy.Bind(scope);
        }
        public void Retire() { count = 0; policy.Retire(); }
        // Called once for each successful typed admission; caller owns current-scope check.
        public bool EmitSplash(FishingEventParticlePolicy.Scope scope, long ordinal, bool currentScope,
            bool admittedActor, bool sameLineOwner, V3? preClearHook, bool strong)
        {
            if (disposed || !policy.TrySplash(scope, ordinal, currentScope, admittedActor, sameLineOwner,
                preClearHook, strong, out var burst)) return false;
            Emit(burst); return true;
        }
        public bool EmitCatch(FishingEventParticlePolicy.Scope scope, long ordinal, bool currentScope,
            string species, V3 receivedPoint)
        {
            if (disposed || !policy.TryCatch(scope, ordinal, currentScope, species, receivedPoint,
                out var burst)) return false;
            Emit(burst); return true;
        }
        void Emit(FishingEventParticlePolicy.Burst burst)
        {
            if (disposed || burst.Colors == null || burst.Colors.Length == 0 || burst.Count < 1 || burst.Count > 18) return;
            for (int i = 0; i < burst.Count; i++)
            {
                var direction = new V3(Unit(), Unit(), Unit());
                if (burst.NormalizeDirection) direction = direction.Unit;
                double speed = Range(burst.SpeedMin, burst.SpeedMax);
                var p = new Particle {
                    Position = burst.Origin, Velocity = direction * speed,
                    Max = Range(burst.LifeMin, burst.LifeMax), Size = Range(burst.SizeMin, burst.SizeMax),
                    Drag = burst.Drag, Color = burst.Colors[UnityEngine.Random.Range(0, burst.Colors.Length)],
                    Ax = Range(-4, 4), Ay = Range(-4, 4)
                };
                p.Life = p.Max;
                // Browser replaces a random existing particle at PCAP, never grows unbounded.
                particles[count < Capacity ? count++ : UnityEngine.Random.Range(0, count)] = p;
            }
        }
        static double Unit() => UnityEngine.Random.value * 2 - 1;
        static double Range(double lo, double hi) => lo + UnityEngine.Random.value * (hi - lo);
        public void Draw(double dt, bool currentScope, V3 origin)
        {
            if (disposed) return;
            if (!currentScope) { Retire(); return; }
            if (double.IsNaN(dt) || double.IsInfinity(dt) || dt < 0) return;
            // Same browser update: expire, exponential drag, then position and cube transform.
            for (int i = count - 1; i >= 0; i--)
            {
                var p = particles[i]; p.Life -= dt;
                if (p.Life <= 0) { particles[i] = particles[--count]; continue; }
                p.Velocity = p.Velocity * Math.Exp(-p.Drag * dt);
                p.Position += p.Velocity * dt;
                particles[i] = p;
            }
            for (int i = 0; i < count; i++)
            {
                var p = particles[i];
                double age = p.Max - p.Life;
                float size = (float)(p.Size * Math.Min(1, p.Life / p.Max * 1.6));
                var matrix = Matrix4x4.TRS(new Vector3((float)(p.Position.X - origin.X), (float)(p.Position.Y - origin.Y),
                    (float)-(p.Position.Z - origin.Z)), Quaternion.Euler((float)(age * p.Ax * Mathf.Rad2Deg),
                    (float)(age * p.Ay * Mathf.Rad2Deg), 0), Vector3.one * size);
                block.SetVector("_Tint", new Vector4(((p.Color >> 16) & 255) / 255f,
                    ((p.Color >> 8) & 255) / 255f, (p.Color & 255) / 255f, 1));
                Graphics.DrawMesh(cube, matrix, material, 0, null, 0, block, ShadowCastingMode.Off, false);
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Retire();
            if (material) UnityEngine.Object.Destroy(material);
            if (cube) UnityEngine.Object.Destroy(cube);
        }
    }
}
