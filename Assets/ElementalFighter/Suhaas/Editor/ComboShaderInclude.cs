using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Adds the shaders used by runtime-created materials to Always Included Shaders before every build.
/// NOTE: this edits ProjectSettings/GraphicsSettings.asset (only when an entry is missing).</summary>
public class ComboShaderInclude : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report) { Ensure(); }

    [MenuItem("Tools/Combo/Ensure Always Included Shaders")]
    public static void Ensure()
    {
        var gs = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        if (gs == null) { Debug.LogError("ComboShaderInclude: GraphicsSettings.asset not found."); return; }
        var so = new SerializedObject(gs);
        SerializedProperty list = so.FindProperty("m_AlwaysIncludedShaders");
        bool changed = false;
        foreach (string name in new[] { ComboMaterials.UrpUnlit, ComboMaterials.SpritesDefault })
        {
            Shader sh = Shader.Find(name);
            if (sh == null) { Debug.LogError("ComboShaderInclude: shader not found: " + name); continue; }
            bool present = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == sh) { present = true; break; }
            if (present) continue;
            list.InsertArrayElementAtIndex(list.arraySize);
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = sh;
            changed = true;
            Debug.Log("ComboShaderInclude: added " + name + " to Always Included Shaders.");
        }
        if (changed) { so.ApplyModifiedPropertiesWithoutUndo(); AssetDatabase.SaveAssets(); }
    }
}
