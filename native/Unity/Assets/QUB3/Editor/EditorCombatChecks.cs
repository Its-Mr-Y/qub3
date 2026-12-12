// Optional Edit-mode check: copy beside Assets/QUB3/Editor/Build.cs and its .meta, then
// run -executeMethod Qub3.UnityClient.Editor.EditorCombatChecks.Run in a private Editor process.
// No Graphics.DrawMeshInstanced invocation: that requires a rendering context.
using System;
using System.Linq;
using Qub3.Native;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class EditorCombatChecks
    {
        static void Require(bool condition, string text)
        {
            if (!condition)
                throw new InvalidOperationException("EditorCombatChecks: " + text);
        }

        static int OwnedMeshes() =>
            Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m && m.name == "Combat pooled cube");

        static int OwnedMaterials() =>
            Resources
                .FindObjectsOfTypeAll<Material>()
                .Count(m =>
                    m && m.name.StartsWith("QUB3 combat instance ", StringComparison.Ordinal)
                );

        public static void Run()
        {
            var shader = Resources.Load<Shader>("CombatAdditive");
            Require(shader && shader.name == "QUB3/CombatAdditive", "resource shader missing");
            Require(!ShaderUtil.ShaderHasError(shader), "combat shader reports an error");
            foreach (var message in ShaderUtil.GetShaderMessages(shader))
                Require(
                    message.severity != ShaderCompilerMessageSeverity.Error,
                    "combat shader compile: " + message.message
                );
            // Rebase in double BEFORE narrowing to float: a far-away absolute origin
            // must not overflow the geometry sent to the GPU.
            const double far = 1000000000;
            Vector3 local = WorldView.Position(new V3(far + 4, 8, far - 3) - new V3(far, 0, far));
            Require(
                local.x == 4
                    && local.y == 8
                    && local.z == 3
                    && !float.IsNaN(local.x)
                    && !float.IsInfinity(local.x),
                "finite origin-relative coordinates"
            );
            int meshes = OwnedMeshes(),
                materials = OwnedMaterials();
            for (int i = 0; i < 16; i++)
            {
                var view = new CombatView();
                try
                {
                    Require(
                        OwnedMeshes() == meshes + 1 && OwnedMaterials() == materials + 5,
                        "single shared mesh and five pooled instanced materials"
                    );
                }
                finally
                {
                    view.Dispose();
                    view.Dispose();
                }
                Require(
                    OwnedMeshes() == meshes && OwnedMaterials() == materials,
                    "Dispose twice must release owned Unity resources (cycle " + i + ")"
                );
            }
            // Source updateAchievementPlume returns for an absent/unknown recipe.
            // Real lifecycle2 exposed Dictionary.TryGetValue(null) for a fresh pilot.
            var plume = new ShipAchievementPlume();
            try
            {
                foreach (string absent in new string[] { null, "", "unknown-native-test-trail" })
                    plume.Draw(0, absent, Color.white, Color.white, Vector3.zero,
                        Quaternion.identity, 1, 0, false, 0);
            }
            finally { plume.Dispose(); plume.Dispose(); }
            Debug.Log(
                "PASS EditorCombatChecks shader, 16 edit-mode combat lifetimes, optional-trail no-draw and double-dispose; no graphical player run"
            );
        }
    }
}
