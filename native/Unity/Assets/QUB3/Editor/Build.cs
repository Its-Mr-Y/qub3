using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Qub3.UnityClient.Editor
{
    public static class Build
    {
        [MenuItem("QUB3/Build Windows native preview")]
        public static void Windows()
        {
            Run(BuildTarget.StandaloneWindows64, "Windows/QUB3-Native.exe");
        }

        [MenuItem("QUB3/Build Linux native preview")]
        public static void Linux()
        {
            Run(BuildTarget.StandaloneLinux64, "Linux/QUB3-Native");
        }

        [MenuItem("QUB3/Build macOS native preview")]
        public static void Mac()
        {
            Run(BuildTarget.StandaloneOSX, "macOS/QUB3-Native.app");
        }

        static void Run(BuildTarget target, string relative)
        {
            FontChecks.Run();
            NativeFlightInputChecks.Run();
            EditorCombatChecks.Run();
            VisualChecks.Run();
            CockpitChecks.Run();
            // Reject missing sector imports, geometry, or lifecycle regressions before packaging.
            SectorArtChecks.Run();
            SectorSkyChecks.Run();
            SectorGateChecks.Run();
            SectorCloudChecks.Run();
            SectorVoxelMeshChecks.Run();
            SectorActorIntegratedChecks.Run();
            SectorRenderChecks.Run();
            SectorLifecycleChecks.Run();
            SectorMegastructurePreloadChecks.Run();
            LiveryResourceChecks.Run();
            // No web view, Electron, browser runtime or hosted game page is included.
            PlayerSettings.companyName = "QUB3";
            PlayerSettings.productName = "QUB3 Native Preview";
            var appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/QUB3/Icons/QUB3-Icon.png");
            if (appIcon)
            {
                PlayerSettings.SetIcons(
                    UnityEditor.Build.NamedBuildTarget.Standalone,
                    new[] { appIcon },
                    IconKind.Any
                );
            }
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.allowFullscreenSwitch = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.enableFrameTimingStats = true;
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.SetScriptingBackend(
                UnityEditor.Build.NamedBuildTarget.Standalone,
                ScriptingImplementation.Mono2x
            );
            // New Input System only; set before build/reload. No legacy Input Manager asset is required.
            var settings = new SerializedObject(
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]
            );
            var input = settings.FindProperty("activeInputHandler");
            if (input != null)
            {
                input.intValue = 1;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Directory.CreateDirectory("Assets/QUB3/Scenes");
            const string scenePath = "Assets/QUB3/Scenes/Bootstrap.unity";
            EditorSceneManager.SaveScene(scene, scenePath);
            var shaders = new SerializedObject(
                AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]
            );
            var always = shaders.FindProperty("m_AlwaysIncludedShaders");
            // Do not force all 16k Standard variants into this voxel renderer.
            for (int i = always.arraySize - 1; i >= 0; i--)
            {
                var shader = always.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (shader && shader.name == "Standard")
                {
                    always.DeleteArrayElementAtIndex(i);
                    if (
                        i < always.arraySize
                        && always.GetArrayElementAtIndex(i).objectReferenceValue == null
                    )
                        always.DeleteArrayElementAtIndex(i);
                }
            }
            foreach (
                string name in new[]
                {
                    "QUB3/OriginalVertexLit",
                    "QUB3/OriginalVertexGlow",
                    "QUB3/OriginalSky",
                    "QUB3/SectorCloud",
                    "QUB3/OriginalCockpit",
                    "QUB3/CockpitFlat",
                    "QUB3/CreatureLit",
                    "QUB3/CreatureGlow",
                    "QUB3/CreatureTransparent",
                    "QUB3/CreatureHalo",
                    "QUB3/CombatAdditive",
                    "QUB3/FishingLit",
                    "QUB3/FishingLine",
                    "QUB3/FishingBasic",
                    "QUB3/ShipFxAdditive",
                    "QUB3/ShipSurfaceCloak",
                    "QUB3/ShipShieldRipple",
                    "QUB3/ShipLiveryFinish",
                    "QUB3/SpaceDust",
                    "QUB3/UltraPostProcess",
                }
            )
            {
                var shader = Shader.Find(name);
                if (!shader)
                    throw new Exception("Missing required shader " + name);
                bool found = false;
                for (int i = 0; i < always.arraySize; i++)
                    if (always.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                        found = true;
                if (!found)
                {
                    int index = always.arraySize;
                    always.InsertArrayElementAtIndex(index);
                    always.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                }
            }
            shaders.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            string output =
                Environment.GetEnvironmentVariable("QUB3_NATIVE_BUILD_DIR")
                ?? Path.GetFullPath("Builds");
            bool profile = Array.IndexOf(Environment.GetCommandLineArgs(), "-qub3Profile") >= 0;
            var result = BuildPipeline.BuildPlayer(
                new BuildPlayerOptions
                {
                    scenes = new[] { scenePath },
                    locationPathName = Path.Combine(output, relative),
                    target = target,
                    options = profile
                        ? BuildOptions.Development | BuildOptions.AllowDebugging
                        : BuildOptions.None,
                }
            );
            if (result.summary.result != BuildResult.Succeeded)
                throw new Exception("Native build failed: " + result.summary.result);
            // Unity can report a successful player while shipping a failed/pink shader. Fail that build explicitly.
            foreach (
                string name in new[]
                {
                    "QUB3/OriginalVertexLit",
                    "QUB3/OriginalVertexGlow",
                    "QUB3/OriginalSky",
                    "QUB3/SectorCloud",
                    "QUB3/OriginalCockpit",
                    "QUB3/CockpitFlat",
                    "QUB3/CreatureLit",
                    "QUB3/CreatureGlow",
                    "QUB3/CreatureTransparent",
                    "QUB3/CreatureHalo",
                    "QUB3/CombatAdditive",
                    "QUB3/FishingLit",
                    "QUB3/FishingLine",
                    "QUB3/FishingBasic",
                    "QUB3/ShipFxAdditive",
                    "QUB3/ShipSurfaceCloak",
                    "QUB3/ShipShieldRipple",
                    "QUB3/ShipLiveryFinish",
                    "QUB3/SpaceDust",
                    "QUB3/UltraPostProcess",
                }
            )
            foreach (var message in ShaderUtil.GetShaderMessages(Shader.Find(name)))
                if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                    throw new Exception(
                        "Native shader compile failed: " + name + " / " + message.message
                    );
            Debug.Log("Native preview built: " + result.summary.outputPath);
        }
    }
}
