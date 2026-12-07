using UnityEngine;

/// <summary>
/// At start: finds Giovanni's DummyTarget and adds the expressive face as a child above it (the dummy cube stays uncovered).
/// The prefab is Prefabs/Suhaas_DummyFace.prefab (editor builder step); in a player build, or when the prefab is missing, the
/// same hierarchy is built in code. No scene edit: the spawner is added at runtime by ComboAchievements.Ensure.
/// </summary>
[DisallowMultipleComponent]
public class ComboFaceSpawner : MonoBehaviour
{
    public const string PrefabPath = "Assets/ElementalFighter/Suhaas/Prefabs/Suhaas_DummyFace.prefab";
    /// <summary>Head plate centre relative to the dummy's centre (the dummy cube spans y 0.5..1.5 in the scenes; the plate floats above it on a short neck, clear of the stage cards below el 2 degrees).</summary>
    public static readonly Vector3 FaceOffset = new Vector3(0f, 1.35f, 0f);

    private void Start()
    {
        DummyTarget dummy = FindAnyObjectByType<DummyTarget>();
        if (dummy == null || dummy.GetComponentInChildren<ComboFace>() != null) return;
        GameObject face = null;
#if UNITY_EDITOR
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab != null) face = Instantiate(prefab);
#endif
        if (face == null) { face = new GameObject("Suhaas_DummyFace"); face.AddComponent<ComboFace>(); }   // ComboFace.Awake builds the parts
        face.name = "Suhaas_DummyFace";
        face.transform.SetParent(dummy.transform, false);
        face.transform.position = dummy.transform.position + FaceOffset;
    }
}
