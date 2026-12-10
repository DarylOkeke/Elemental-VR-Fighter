#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Put in an Editor folder (e.g. Assets/BendingMultiplayer/Scripts/Editor).
/// Fixes purple particles / missing ultimate details in BUILDS: the bending scripts load shaders by name with
/// Shader.Find("Gio/..."), and Unity strips any shader no material references from a build. This adds them to
/// Project Settings > Graphics > Always Included Shaders.
/// Menu: Bending > Fight > 9. Include Bending Shaders In Builds
/// </summary>
public static class IncludeBendingShaders
{
    static readonly string[] ExtraNames =
    {
        "Universal Render Pipeline/Particles/Unlit",
        "Universal Render Pipeline/Particles/Simple Lit",
        "Universal Render Pipeline/Particles/Lit",
        "Universal Render Pipeline/Unlit",
        "Universal Render Pipeline/Lit",
        "Sprites/Default",
    };

    [MenuItem("Bending/Fight/9. Include Bending Shaders In Builds")]
    static void Run()
    {
        HashSet<Shader> wanted = new HashSet<Shader>();

        // 1) every custom shader asset in the project (Gio/... and anything else that lives in Assets)
        foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets" }))
        {
            Shader s = AssetDatabase.LoadAssetAtPath<Shader>(AssetDatabase.GUIDToAssetPath(guid));
            if (s != null && !s.name.StartsWith("Hidden/")) wanted.Add(s);
        }

        // 2) shaders used by materials on particle systems in prefabs (catches purple fireballs from unsupported/stripped shaders)
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (go == null) continue;
            foreach (ParticleSystemRenderer r in go.GetComponentsInChildren<ParticleSystemRenderer>(true))
                foreach (Material m in r.sharedMaterials)
                    if (m != null && m.shader != null) wanted.Add(m.shader);
        }

        foreach (string n in ExtraNames)
        {
            Shader s = Shader.Find(n);
            if (s != null) wanted.Add(s);
        }

        SerializedObject gs = new SerializedObject(GraphicsSettings.GetGraphicsSettings());
        SerializedProperty list = gs.FindProperty("m_AlwaysIncludedShaders");
        HashSet<Object> have = new HashSet<Object>();
        for (int i = 0; i < list.arraySize; i++) have.Add(list.GetArrayElementAtIndex(i).objectReferenceValue);

        List<string> added = new List<string>();
        foreach (Shader s in wanted)
        {
            if (have.Contains(s)) continue;
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = s;
            added.Add(s.name);
        }
        gs.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();

        Debug.Log("[Bending] Added " + added.Count + " shader(s) to Always Included Shaders:\n" + string.Join("\n", added.OrderBy(x => x)));
        EditorUtility.DisplayDialog("Bending shaders", "Added " + added.Count + " shader(s) to Always Included Shaders.\nRebuild the player to see the fix.", "OK");
    }
}
#endif
