#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// <summary>Command-line build: -executeMethod WarZone.EditorTools.BuildScript.BuildAndroid
    /// Optional: -customBuildPath &lt;folder&gt;  (default: build/Android)</summary>
    public static class BuildScript
    {
        const string Scene = "Assets/Scenes/Main.unity";

        [MenuItem("WAR ZONE/Build Android APK")]
        public static void BuildAndroid()
        {
            WarZoneUrpSetup.ConfigureForBuild();
        UnityEditor.PlayerSettings.stripEngineCode = false;
        UnityEditor.PlayerSettings.SetUseDefaultGraphicsAPIs(UnityEditor.BuildTarget.Android, false);
        UnityEditor.PlayerSettings.SetGraphicsAPIs(UnityEditor.BuildTarget.Android, new[] { UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3 });

            string dir = Arg("-customBuildPath") ?? "build/Android";
            Directory.CreateDirectory(dir);
            string apk = Path.Combine(dir, "WarZone.apk");

            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.optimizedFramePacing = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.warzone.lastsurvivor");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = apk,
                target = BuildTarget.Android,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            Debug.Log("WAR ZONE build result: " + summary.result + " size=" + summary.totalSize + " errors=" + summary.totalErrors);
            if (summary.result != BuildResult.Succeeded)
                EditorApplication.Exit(1);
        }

        public static void BuildAndroidWithPhase1()
        {
            Phase1AssetImporter.Prepare();
            BuildAndroid();
        }

        static string Arg(string name)
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == name) return a[i + 1];
            return null;
        }
    }

    /// <summary>Guarantees runtime shaders survive stripping for any build (menu or CI).</summary>
    class ShaderPreprocess : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) { WarZoneUrpSetup.EnsureAlwaysIncludedShaders(); }
    }
}
#endif
