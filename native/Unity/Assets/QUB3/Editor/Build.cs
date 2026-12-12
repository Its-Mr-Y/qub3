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
            // No web view, Electron, browser runtime or hosted game page is included.
            PlayerSettings.companyName = "QUB3";
            PlayerSettings.productName = "QUB3 Native Preview";
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.enableFrameTimingStats = true;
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
            var standard = Shader.Find("Standard");
            if (standard == null)
                throw new Exception("Built-in Standard shader unavailable");
            int index = always.arraySize;
            always.InsertArrayElementAtIndex(index);
            always.GetArrayElementAtIndex(index).objectReferenceValue = standard;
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
            Debug.Log("Native preview built: " + result.summary.outputPath);
        }
    }
}
