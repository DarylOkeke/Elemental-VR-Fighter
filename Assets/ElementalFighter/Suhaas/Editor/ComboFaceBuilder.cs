using UnityEditor;
using UnityEngine;

/// <summary>Tools > Suhaas > Build dummy face prefab: materials in Prefabs/Materials, prefab in Prefabs/Suhaas_DummyFace.prefab.</summary>
public static class ComboFaceBuilder
{
    private const string MatFolder = "Assets/ElementalFighter/Suhaas/Prefabs/Materials/";

    [MenuItem("Tools/Suhaas/Build dummy face prefab")]
    public static void Build()
    {
        var m = new FaceMaterials
        {
            plate = Save(FaceMaterials.Make("Face_Plate", Color.white)), outline = Save(FaceMaterials.Make("Face_Outline", new Color(0.08f, 0.06f, 0.1f))),
            dark = Save(FaceMaterials.Make("Face_Dark", new Color(0.07f, 0.05f, 0.09f))), white = Save(FaceMaterials.Make("Face_White", Color.white)),
            sweat = Save(FaceMaterials.Make("Face_Sweat", new Color(0.45f, 0.8f, 1f)))
        };
        var root = new GameObject("Suhaas_DummyFace");
        ComboFace.Build(root.transform, m);
        root.AddComponent<ComboFace>();
        PrefabUtility.SaveAsPrefabAsset(root, ComboFaceSpawner.PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("[ComboFaceBuilder] Built " + ComboFaceSpawner.PrefabPath);
    }

    private static Material Save(Material mat)
    {
        string path = MatFolder + mat.name + ".mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) { Object.DestroyImmediate(mat); return existing; }
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }
}
