using System.IO;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

internal static class PracticeStockControllerImport
{
    const string Toolkit = "com.unity.xr.interaction.toolkit";
    const string ModelFolder = "Assets/ElementalFighter/Daryl/Resources/PracticeControllerStock";
    const string ModelPath = ModelFolder + "/UniversalController.fbx";

    [InitializeOnLoadMethod]
    static void Schedule()
    {
        EditorApplication.delayCall += ImportIfNeeded;
    }

    [MenuItem("Elemental/Lab/Install stock controller visuals")]
    static void InstallFromMenu()
    {
        if (EnsureModel())
            Debug.Log("Unity XRI stock controller model is ready. Stop and restart Play to refresh it.");
        else
            Debug.LogWarning("The XRI Starter Assets controller model was not found. Check that XR Interaction Toolkit 3.5.1 has finished installing.");
    }

    static void ImportIfNeeded() => EnsureModel();

    internal static bool EnsureModel()
    {
        string destination = Path.Combine(Application.dataPath, "ElementalFighter", "Daryl", "Resources",
            "PracticeControllerStock", "UniversalController.fbx");
        if (File.Exists(destination)) return ConfirmModel();
        foreach (var package in PackageInfo.GetAllRegisteredPackages())
        {
            if (package.name != Toolkit) continue;
            string source = Path.Combine(package.resolvedPath, "Samples~", "Starter Assets", "Models", "UniversalController.fbx");
            if (!File.Exists(source)) return false;

            // bring in only the stock mesh, not the rig, input map or sample scene
            string folder = Path.GetDirectoryName(destination);
            Directory.CreateDirectory(folder);
            string notice = Path.Combine(package.resolvedPath, "LICENSE.md");
            if (File.Exists(notice)) File.Copy(notice, Path.Combine(folder, "Unity-XRI-License.txt"), true);
            File.Copy(source, destination, false);
            return ConfirmModel();
        }
        return false;
    }

    static bool ConfirmModel()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) != null) return true;
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        return AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) != null;
    }
}

internal sealed class PracticeStockModelSettings : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (assetPath != "Assets/ElementalFighter/Daryl/Resources/PracticeControllerStock/UniversalController.fbx") return;
        var model = (ModelImporter)assetImporter;
        model.materialImportMode = ModelImporterMaterialImportMode.None;
        model.importAnimation = false;
    }
}
