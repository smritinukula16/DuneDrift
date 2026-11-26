using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DuneDrift.EditorTools
{
    /// <summary>
    /// Player builds for the vertical slice. Menu: Dune Drift ▸ Build ▸ …  Batch:
    ///   Unity -batchmode -quit -projectPath . -executeMethod DuneDrift.EditorTools.BuildScript.BuildMacOS
    ///   (… BuildWindows / BuildAndroid). Output goes to Builds/&lt;Platform&gt;/. Each method throws (non-zero exit)
    /// if the platform module is missing or the build fails, so a "success" is never silently claimed.
    /// </summary>
    public static class BuildScript
    {
        public const string Version = "0.9.0";
        private const string OutputRoot = "Builds";

        [MenuItem("Dune Drift/Build/macOS", priority = 20)]
        public static void BuildMacOS()
        {
            ConfigureCommon();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Build(BuildTarget.StandaloneOSX, BuildTargetGroup.Standalone, $"{OutputRoot}/macOS/DuneDrift.app");
        }

        [MenuItem("Dune Drift/Build/Windows (x64)", priority = 21)]
        public static void BuildWindows()
        {
            ConfigureCommon();
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Build(BuildTarget.StandaloneWindows64, BuildTargetGroup.Standalone, $"{OutputRoot}/Windows/DuneDrift.exe");
        }

        [MenuItem("Dune Drift/Build/Android (APK)", priority = 22)]
        public static void BuildAndroid()
        {
            ConfigureCommon();
            ConfigureAndroid();
            Build(BuildTarget.Android, BuildTargetGroup.Android, $"{OutputRoot}/Android/DuneDrift.apk");
        }

        [MenuItem("Dune Drift/Build/Configure Android Settings Only", priority = 40)]
        public static void ConfigureAndroid()
        {
            var android = NamedBuildTarget.Android;
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);      // required for ARM64 / Play Store
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.bundleVersionCode = 1;
            PlayerSettings.Android.renderOutsideSafeArea = true;   // UI handles the safe area itself
            EditorUserBuildSettings.buildAppBundle = false;         // APK for side-loading; switch to AAB for Play
        }

        private static void ConfigureCommon()
        {
            DuneDriftProjectSetup.ConfigureProject();
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.visibleInBackground = true;
        }

        private static void Build(BuildTarget target, BuildTargetGroup group, string path)
        {
            if (!BuildPipeline.IsBuildTargetSupported(group, target))
                throw new BuildFailedException($"{target} build support is not installed. Add it in Unity Hub ▸ Installs ▸ 6000.3.8f1 ▸ Add modules.");

            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new BuildFailedException("No scenes in Build Settings. Run Dune Drift ▸ 2. Build Gameplay Scene first.");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = path,
                target = target,
                targetGroup = group,
                options = BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"{target} build {summary.result}: {summary.totalErrors} error(s). See the Editor log.");
            Debug.Log($"[Dune Drift] {target} build succeeded: {path} ({summary.totalSize / (1024f * 1024f):0.0} MB, {summary.totalTime.TotalSeconds:0}s)");
        }
    }
}
