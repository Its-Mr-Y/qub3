using System;
using Qub3.Native;
using Qub3.Native.Proposed.MiningAdapter;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Advisory local tool/target display. Only accepted vx/vr and cg mutate World/profile.
    // A beam is not a hit, a cooldown, an ore yield or a request to mine.
    public sealed class MiningView : MonoBehaviour
    {
        readonly ProposedMiningFrameAdapter frames = new ProposedMiningFrameAdapter();
        Mesh mesh;
        Material material;
        GameObject beam;
        MiningFrameResult result;
        long frame;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        // Renderer state only; neither a GPU-pixel witness nor a server mining outcome.
        public bool BeamRendererEnabledForSmoke => beam && beam.activeInHierarchy
            && result != null && result.TryPresentationSnapshot(out _, out var current)
            && current?.Beam?.Visible == true;
        public bool FerriteCandidateForSmoke => result != null
            && result.TryPresentationSnapshot(out var status, out var current)
            && status == MiningFrameStatus.Known && current?.HitKnown == true
            && current.Hit?.Ore == 0;
#endif
        public string Readout => result != null && result.IsCurrent && result.Status == MiningFrameStatus.Known
            ? result.Presentation?.Readout : null;
        public string ReadoutColor => result != null && result.IsCurrent && result.Status == MiningFrameStatus.Known
            ? result.Presentation?.ReadoutColor : null;
        // HUD reads a paired text/color snapshot at this OnGUI invocation only;
        // both values receive the same full source/fit/pose/occupancy validation.
        public bool TryReadout(out string text, out string color)
        {
            text = color = null;
            return result != null && result.TryKnownReadout(out text, out color);
        }

        void Awake()
        {
            Shader shader = Resources.Load<Shader>("CombatAdditive");
            if (!shader) throw new InvalidOperationException("Missing native additive beam shader");
            material = new Material(shader) { name = "QUB3 mining additive beam" };
            var vertices = new Vector3[12];
            var triangles = new int[36];
            for (int i = 0; i < 6; i++)
            {
                float a = 2 * Mathf.PI * i / 6;
                vertices[i * 2] = new Vector3(Mathf.Cos(a) * .22f, -.5f, Mathf.Sin(a) * .22f);
                vertices[i * 2 + 1] = new Vector3(vertices[i * 2].x, .5f, vertices[i * 2].z);
                int j = (i + 1) % 6, t = i * 6;
                triangles[t] = i * 2; triangles[t + 1] = i * 2 + 1; triangles[t + 2] = j * 2;
                triangles[t + 3] = j * 2; triangles[t + 4] = i * 2 + 1; triangles[t + 5] = j * 2 + 1;
            }
            mesh = new Mesh { name = "QUB3 open six-sided mining cylinder", vertices = vertices, triangles = triangles };
            mesh.RecalculateBounds();
            beam = new GameObject("QUB3 local mining beam");
            beam.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = beam.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock();
            block.SetColor("_Tint", Color.white);
            renderer.SetPropertyBlock(block);
            beam.SetActive(false);
        }

        public void Retire()
        {
            frames.Retire();
            result = null;
            if (beam) beam.SetActive(false);
        }

        // Host invokes AFTER Pump, tether capture, all admitted fixed steps and WorldView.Draw.
        // Renderer identity and readiness are explicitly host-attested, never inferred from a ray.
        public void Draw(Game game, WorldView view, V3 visual, bool admitted, bool tool,
            bool fire1, bool fire2, bool fishActiveKnown, bool fishActive)
        {
            Retire();
            if (!admitted || !view || !view.VisualReady || game == null || game.Sector == "hub") return;
            var attestation = new MiningFrameAdmission {
                AfterPump = true, PresentationAdmitted = admitted, VisualWorldReady = view.VisualReady
            };
            if (!frames.TryCapture(game, ++frame, attestation, out var capture, out _)) return;
            double? xp = game.TryMiningXP(out var acceptedXP) ? acceptedXP : (double?)null;
            result = capture.Evaluate(new MiningFrameKnownInput {
                Tool = tool, Released = !(fire1 || fire2), Fire1 = fire1, Fire2 = fire2,
                FishActive = fishActiveKnown ? (bool?)fishActive : null,
                HudAdmitted = admitted, MiningXP = xp, VisualPosition = visual,
                AimKnown = true, AimDirection = null, // current native shot aim is nose (no target/lead claim)
                WhaleKnowledge = game.Whale == null ? MiningWhaleKnowledge.KnownNoActualView
                    : MiningWhaleKnowledge.Unknown,
                OpacityRandom = UnityEngine.Random.value // visual opacity only, never source outcomes
            });
            if (!result.TryPresentationSnapshot(out var status, out var presentation)
                || status == MiningFrameStatus.Invalidated || status == MiningFrameStatus.Unknown) return;
            var b = presentation?.Beam;
            if (b == null || !b.Visible) return;
            beam.transform.position = view.Relative(b.Midpoint);
            beam.transform.rotation = WorldView.Rotation(b.RotationFromUp);
            beam.transform.localScale = new Vector3(1, (float)b.Length, 1);
            // Additive shader uses Blend One One, so opacity scales RGB rather than only alpha.
            material.color = new Color((float)b.Opacity * 95f / 255,
                (float)b.Opacity * 247f / 255, (float)b.Opacity * 230f / 255, 1);
            beam.SetActive(true);
        }

        void OnDestroy()
        {
            Retire();
            if (beam) Destroy(beam);
            if (mesh) Destroy(mesh);
            if (material) Destroy(material);
        }
    }
}
