using System.IO;
using UnityEditor;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

internal static class PracticeStockControllerImport
{
    const string Toolkit = "com.unity.xr.interaction.toolkit";
    const string SamplePath = "Assets/Samples/XR Interaction Toolkit/3.5.1/Starter Assets";
    const string SourceRig = SamplePath + "/Prefabs/XR Origin (XR Rig).prefab";
    const string ResourcesFolder = "Assets/ElementalFighter/Daryl/Resources/PracticeControllerStock";
    const string PracticeRig = ResourcesFolder + "/Practice XRI Rig.prefab";

    [InitializeOnLoadMethod]
    static void Schedule()
    {
        EditorApplication.delayCall += ImportIfNeeded;
    }

    [MenuItem("Elemental/Lab/Install stock XR practice rig")]
    static void InstallFromMenu()
    {
        if (EnsureModel())
            Debug.Log("Stock XRI practice controllers are ready. Restart Play.");
        else
            Debug.Log("Let Unity finish importing XRI Starter Assets, then restart Play.");
    }

    static void ImportIfNeeded() => EnsureModel();

    internal static bool EnsureModel()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PracticeRig) != null) return true;

        string sampleDirectory = ProjectFile(SamplePath);
        if (!File.Exists(ProjectFile(SourceRig)))
        {
            foreach (var package in PackageInfo.GetAllRegisteredPackages())
            {
                if (package.name != Toolkit || package.version != "3.5.1") continue;
                string source = Path.Combine(package.resolvedPath, "Samples~", "Starter Assets");
                if (!Directory.Exists(source)) return false;
                CopySample(source, sampleDirectory);
                Directory.CreateDirectory(ProjectFile(ResourcesFolder));
                string notice = Path.Combine(package.resolvedPath, "LICENSE.md");
                if (File.Exists(notice))
                    File.Copy(notice, ProjectFile(ResourcesFolder + "/Unity-XRI-License.txt"), true);
                AssetDatabase.Refresh();
                return false;
            }
            return false;
        }

        if (AssetDatabase.LoadAssetAtPath<GameObject>(SourceRig) == null || EditorApplication.isCompiling)
            return false;

        UpgradeMaterial("Controller_White");
        UpgradeMaterial("Controller_Grey");
        Directory.CreateDirectory(ProjectFile(ResourcesFolder));
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        if (!File.Exists(ProjectFile(PracticeRig)) && !AssetDatabase.CopyAsset(SourceRig, PracticeRig))
            return false;
        AssetDatabase.ImportAsset(PracticeRig, ImportAssetOptions.ForceSynchronousImport);
        return AssetDatabase.LoadAssetAtPath<GameObject>(PracticeRig) != null;
    }

    static string ProjectFile(string path)
    {
        return Path.Combine(Path.GetDirectoryName(Application.dataPath), path);
    }

    static void CopySample(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in Directory.GetFiles(source))
        {
            string name = Path.GetFileName(file);
            if (name == "Editor.meta" || name.StartsWith("DemoScene.")) continue;
            string target = Path.Combine(destination, name);
            if (!File.Exists(target)) File.Copy(file, target);
        }
        foreach (string directory in Directory.GetDirectories(source))
        {
            string name = Path.GetFileName(directory);
            if (name != "Editor") CopySample(directory, Path.Combine(destination, name));
        }
    }

    static void UpgradeMaterial(string name)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(SamplePath + "/Materials/" + name + ".mat");
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (material == null || shader == null || material.shader == shader) return;
        Color color = material.color;
        Texture occlusion = material.HasProperty("_OcclusionMap") ? material.GetTexture("_OcclusionMap") : null;
        material.shader = shader;
        material.SetColor("_BaseColor", color);
        if (occlusion != null)
        {
            material.SetTexture("_OcclusionMap", occlusion);
            material.EnableKeyword("_OCCLUSIONMAP");
        }
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssetIfDirty(material);
    }
}
