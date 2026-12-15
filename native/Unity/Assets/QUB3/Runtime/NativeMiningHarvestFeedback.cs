using System;
using Qub3.Native;
using Qub3.Native.AudioPreview;
using UnityEngine;
using UnityEngine.Rendering;

namespace Qub3.UnityClient
{
    // Pure presentation of a typed *already changed* accepted vx. Game/World owns
    // mutation, grants and mining intent; this component neither raycasts nor edits.
    public sealed class NativeMiningHarvestFeedback : MonoBehaviour
    {
        const string Pref = "qub3.native.soundtrack.";
        const int Pool = 4;
        readonly AudioSource[] voices = new AudioSource[Pool];
        readonly AudioClip[] clips = new AudioClip[MiningHarvestAudioCatalog.Parts.Length];
        readonly double[] lastSound = { double.NegativeInfinity, double.NegativeInfinity };
        readonly Material[] materials = new Material[5];
        readonly Matrix4x4[][] instances = new Matrix4x4[5][];
        readonly Vector4[][] tints = new Vector4[5][];
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[5];
        readonly int[] counts = new int[5];
        readonly Particle[] particles = new Particle[MiningHarvestFeedback.ParticleCapacity];
        Mesh cube;
        int count, cursor;
        bool ready, muted;
        volatile bool rebuildPending;
        float master = .8f, effects = 1;
        object lastWriter;
        World scopedWorld;
        MiningHarvestScope scope;

        struct Particle
        {
            public V3 Position, Velocity;
            public double Life, Maximum, Size, Ax, Ay;
            public int Material;
        }

        void Awake()
        {
            Shader shader = Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing owned ore debris shader");
            cube = MakeCube();
            for (int i = 0; i < materials.Length; i++)
            {
                instances[i] = new Matrix4x4[MiningHarvestFeedback.ParticleCapacity];
                tints[i] = new Vector4[MiningHarvestFeedback.ParticleCapacity];
                for (int n = 0; n < tints[i].Length; n++) tints[i][n] = Vector4.one;
                blocks[i] = new MaterialPropertyBlock();
                blocks[i].SetVectorArray("_Tint", tints[i]);
                int hex = MiningHarvestFeedback.Color(i);
                materials[i] = new Material(shader)
                {
                    name = "QUB3 accepted ore debris " + i,
                    enableInstancing = true,
                    color = new Color((hex >> 16 & 255) / 255f,
                        (hex >> 8 & 255) / 255f, (hex & 255) / 255f),
                };
            }
            for (int i = 0; i < voices.Length; i++)
            {
                var child = new GameObject("QUB3 accepted mine sound " + i);
                child.transform.SetParent(transform, false);
                var source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                NativeAudioReverb.Add(child);
                source.spatialBlend = 0; // only the local miner gets a nonpositional cue
                voices[i] = source;
            }
            Rebuild();
            AudioSettings.OnAudioConfigurationChanged += Changed;
        }

        static Mesh MakeCube()
        {
            var mesh = new Mesh { name = "QUB3 bounded ore debris cube" };
            mesh.vertices = new[] {
                new Vector3(-.5f,-.5f,-.5f),new Vector3(.5f,-.5f,-.5f),
                new Vector3(.5f,.5f,-.5f),new Vector3(-.5f,.5f,-.5f),
                new Vector3(-.5f,-.5f,.5f),new Vector3(.5f,-.5f,.5f),
                new Vector3(.5f,.5f,.5f),new Vector3(-.5f,.5f,.5f)
            };
            mesh.triangles = new[] {
                0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,
                2,3,7,2,7,6,1,2,6,1,6,5,3,0,4,3,4,7
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        void Changed(bool deviceChanged) { ready = false; rebuildPending = true; }
        void Update() { if (rebuildPending) { rebuildPending = false; Rebuild(); } }
        void Rebuild()
        {
            ready = false;
            Retire();
            int rate = AudioSettings.outputSampleRate;
            if (rate < 8000 || rate > 384000) rate = 48000;
            for (int i = 0; i < clips.Length; i++)
            {
                var old = clips[i];
                float[] pcm = CombatSfxDsp.RenderParts(MiningHarvestAudioCatalog.Parts[i], rate);
                var clip = AudioClip.Create("QUB3 accepted mine " + (MiningHarvestSound)i,
                    pcm.Length, 1, rate, false);
                clip.SetData(pcm, 0);
                clips[i] = clip;
                if (old != null) Destroy(old);
            }
            ready = true;
        }

        public void Retire()
        {
            count = cursor = 0;
            lastWriter = null;
            scopedWorld = null;
            for (int i = 0; i < lastSound.Length; i++) lastSound[i] = double.NegativeInfinity;
            foreach (var source in voices)
                if (source != null) { source.Stop(); source.clip = null; }
        }

        public void SetBus(bool busMuted)
        {
            busMuted |= NativeAudioBus.BackgroundMuted;
            float m = PlayerPrefs.GetFloat(Pref + "master", .8f);
            float fx = PlayerPrefs.GetFloat(Pref + "sfx", 1f);
            m = float.IsNaN(m) || float.IsInfinity(m) ? .8f : Mathf.Clamp01(m);
            fx = float.IsNaN(fx) || float.IsInfinity(fx) ? 1f : Mathf.Clamp01(fx);
            if (master == m && effects == fx && muted == busMuted) return;
            master = m; effects = fx; muted = busMuted;
            foreach (var voice in voices)
                if (voice != null) voice.volume = muted ? 0 : master * effects;
        }

        // Call synchronously after World.Mine changed and after the source preimage
        // was captured. Older writer witnesses cannot replay when newer edits arrive.
        public bool Accept(MiningHarvestCut cut, Game game, bool lowQuality,
            double audioSeconds, bool busMuted)
        {
            busMuted |= NativeAudioBus.BackgroundMuted;
            if (!isActiveAndEnabled || !ready || game == null || game.World == null || !game.Playing
                || !game.Session.Connected || game.Generation != game.Session.Generation
                || !game.World.StrictSector || !game.World.Ready || !game.World.Edits.Ready
                || !ReferenceEquals(cut.WorldIdentity, game.World)
                || !ReferenceEquals(game.World.WriterWitness, cut.WriterWitness)
                || !game.World.Edits.TryGetField(cut.FieldId, out var field)
                || !field.IsCurrent || !ReferenceEquals(field, cut.FieldIdentity)
                || cut.VoxelIndex < 0 || cut.VoxelIndex >= field.CellCount
                || !field.IsRemoved(cut.VoxelIndex)) return false;
            var current = new MiningHarvestScope(game.Generation, game.WorldEpoch,
                game.MatchMid, game.Predictor.Spawn);
            if (!current.Equals(cut.Scope) || !current.Valid) return false;
            bool owned = false;
            foreach (var body in game.World.Bodies)
                if (body != null && ReferenceEquals(body.Field, field)
                    && body.SourceId == cut.FieldId) { owned = true; break; }
            if (!owned || ReferenceEquals(lastWriter, cut.WriterWitness)) return false;
            if (!ReferenceEquals(scopedWorld, game.World) || !scope.Equals(current))
            {
                Retire();
                scopedWorld = game.World;
                scope = current;
            }
            lastWriter = cut.WriterWitness;
            for (int n = 0; n < MiningHarvestFeedback.Count(lowQuality); n++)
            {
                if (!MiningHarvestFeedback.TryParticle(cut, UnityEngine.Random.value,
                    UnityEngine.Random.value, UnityEngine.Random.value,
                    UnityEngine.Random.value, UnityEngine.Random.value, out var particle)) continue;
                int i = count < particles.Length ? count++ : UnityEngine.Random.Range(0, count);
                particles[i] = new Particle {
                    Position = particle.Position, Velocity = particle.Velocity,
                    Life = particle.Life, Maximum = particle.Life, Size = particle.Size,
                    Ax = (UnityEngine.Random.value * 2 - 1) * 4,
                    Ay = (UnityEngine.Random.value * 2 - 1) * 4,
                    Material = cut.Material
                };
            }
            if (cut.OwnMiner && !busMuted && !double.IsNaN(audioSeconds)
                && !double.IsInfinity(audioSeconds) && audioSeconds >= 0)
            {
                int index = (int)MiningHarvestAudioCatalog.ForMaterial(cut.Material);
                if (audioSeconds - lastSound[index] >= .035)
                {
                    SetBus(busMuted);
                    var voice = voices[cursor]; cursor = (cursor + 1) % voices.Length;
                    voice.Stop(); voice.clip = clips[index]; voice.volume = master * effects;
                    voice.Play(); // returns void: NOT audio callback/physical output proof
                    lastSound[index] = audioSeconds;
                }
            }
            return true;
        }

        // Host calls AFTER WorldView.Draw; each saved world point is re-based against
        // that frame's actual origin, never the rock center or yesterday's transform.
        public void Draw(Game game, WorldView view, double elapsedSeconds)
        {
            if (count == 0) return;
            if (!isActiveAndEnabled || game == null || view == null || !view.VisualReady
                || !ReferenceEquals(scopedWorld, game.World)
                || !scope.Equals(new MiningHarvestScope(game.Generation, game.WorldEpoch,
                    game.MatchMid, game.Predictor.Spawn)) || !game.World.Ready)
            { Retire(); return; }
            double dt = double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds)
                ? 0 : Math.Max(0, Math.Min(elapsedSeconds, .1));
            Array.Clear(counts, 0, counts.Length);
            for (int i = count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Life -= dt;
                if (p.Life <= 0) { particles[i] = particles[--count]; continue; }
                p.Velocity *= Math.Exp(-1.5 * dt);
                p.Position += p.Velocity * dt;
                particles[i] = p;
                int group = p.Material;
                if (group < 0 || group >= counts.Length) continue;
                double age = p.Maximum - p.Life;
                double scale = p.Size * Math.Min(1, p.Life / p.Maximum * 1.6);
                instances[group][counts[group]++] = Matrix4x4.TRS(view.Relative(p.Position),
                    Quaternion.Euler((float)(age * p.Ax * Mathf.Rad2Deg),
                        (float)(age * p.Ay * Mathf.Rad2Deg), 0),
                    Vector3.one * (float)scale);
            }
            for (int i = 0; i < counts.Length; i++)
                if (counts[i] != 0)
                    Graphics.DrawMeshInstanced(cube, 0, materials[i], instances[i], counts[i],
                        blocks[i], ShadowCastingMode.Off, false);
        }

        void OnDisable() => Retire();
        void OnDestroy()
        {
            AudioSettings.OnAudioConfigurationChanged -= Changed;
            Retire();
            foreach (var clip in clips) if (clip != null) Destroy(clip);
            foreach (var material in materials) if (material != null) Destroy(material);
            if (cube != null) Destroy(cube);
            foreach (var source in voices)
                if (source != null) Destroy(source.gameObject);
        }
    }
}
