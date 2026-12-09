using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

public static class ElementalLabAndroidBuild
{
    private const string Scene = "Assets/ElementalFighter/Daryl/PracticeArena.unity";

    [MenuItem("Elemental/Lab/Build private Quest practice APK")]
    public static void Build()
    {
        var project = Directory.GetParent(Application.dataPath);
        if (project == null || project.Parent == null ||
            !File.Exists(Path.Combine(project.FullName, ".elemental-lab")))
            throw new BuildFailedException("Create the .elemental-lab marker in a separate, disposable lab clone first.");

        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android ||
            !BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            throw new BuildFailedException("Switch this copy to Android in File > Build Profiles first.");

        var drive = new DriveInfo(project.Root.FullName);
        if (drive.AvailableFreeSpace < 4L * 1024 * 1024 * 1024)
            throw new BuildFailedException("Free at least 4 GiB on the build drive before attempting a local Android build.");

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(Scene) == null)
            throw new BuildFailedException("The XR-enabled practice scene is missing.");

        if (!PracticeStockControllerImport.EnsureModel())
            Debug.LogWarning("Stock XRI controller model unavailable; the practice build will use the fallback visual.");

        var xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (xr == null || xr.Manager == null || settings == null ||
            !HasOpenXRLoader(xr.Manager) || !HasFeature(settings, "MetaQuestFeature") ||
            !(HasFeature(settings, "OculusTouchControllerProfile") ||
              HasFeature(settings, "MetaQuestTouchPlusControllerProfile")))
            throw new BuildFailedException("Check Android OpenXR, Meta Quest Support and a Touch controller profile in this copy.");

        string output = Path.Combine(project.Parent.FullName, "LabBuild",
            "ElementalPractice-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".apk");
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var target = NamedBuildTarget.Android;
        var backend = PlayerSettings.GetScriptingBackend(target);
        var architectures = PlayerSettings.Android.targetArchitectures;
        var packageId = PlayerSettings.GetApplicationIdentifier(target);
        bool customKeystore = PlayerSettings.Android.useCustomKeystore;
        bool bundle = EditorUserBuildSettings.buildAppBundle;
        try
        {
            PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetApplicationIdentifier(target, "com.elementalfighter.practice.lab");
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.buildAppBundle = false;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = output,
                target = BuildTarget.Android,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Quest practice build failed: " + report.summary.result);
            Debug.Log("Private practice APK: " + output);
        }
        finally
        {
            EditorUserBuildSettings.buildAppBundle = bundle;
            PlayerSettings.Android.useCustomKeystore = customKeystore;
            PlayerSettings.SetApplicationIdentifier(target, packageId);
            PlayerSettings.Android.targetArchitectures = architectures;
            PlayerSettings.SetScriptingBackend(target, backend);
        }
    }

    private static bool HasOpenXRLoader(UnityEngine.XR.Management.XRManagerSettings manager)
    {
        foreach (var loader in manager.activeLoaders)
            if (loader is OpenXRLoader) return true;
        return false;
    }

    private static bool HasFeature(OpenXRSettings settings, string type)
    {
        foreach (var feature in settings.GetFeatures<OpenXRFeature>())
            if (feature.enabled && feature.GetType().Name == type) return true;
        return false;
    }
}
