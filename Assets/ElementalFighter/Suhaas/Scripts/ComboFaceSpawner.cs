using UnityEngine;

/// <summary>
/// At start: finds Giovanni's DummyTarget and puts the expressive face above it (the dummy cube stays uncovered).
/// The prefab is Prefabs/Suhaas_DummyFace.prefab (editor builder step); in a player build, or when the prefab is missing, the
/// same hierarchy is built in code. No scene edit: the spawner is added at runtime by ComboAchievements.Ensure.
///
/// The face is a SCENE ROOT object, not a child of the dummy: ComboSequenceRunner switches the dummy off (SetActive(false)) as soon
/// as the sequences are on (Level 3 starts like that), and a child would vanish with it. The dummy is also searched including
/// inactive objects, because by the time this runs it may already be switched off.
/// </summary>
[DisallowMultipleComponent]
public class ComboFaceSpawner : MonoBehaviour
{
    public const string PrefabPath = "Assets/ElementalFighter/Suhaas/Prefabs/Suhaas_DummyFace.prefab";
    /// <summary>Head plate centre relative to the dummy's centre (the dummy cube spans y 0.5..1.5 in the scenes; the plate floats above it on a short neck, clear of the stage cards below el 2 degrees).</summary>
    public static readonly Vector3 FaceOffset = new Vector3(0f, 1.35f, 0f);

    private void Start()
    {
        if (FindAnyObjectByType<ComboFace>(FindObjectsInactive.Include) != null) return;
        DummyTarget dummy = FindAnyObjectByType<DummyTarget>(FindObjectsInactive.Include);
        if (dummy == null) return;
        GameObject face = null;
#if UNITY_EDITOR
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab != null) face = Instantiate(prefab);
#endif
        if (face == null) { face = new GameObject("Suhaas_DummyFace"); face.AddComponent<ComboFace>(); }   // ComboFace.Awake builds the parts
        face.name = "Suhaas_DummyFace";
        face.transform.SetParent(null, true);                                   // scene root: independent of the dummy being switched off
        face.transform.position = dummy.transform.position + FaceOffset;
        face.SetActive(true);
        ComboFace cf = face.GetComponent<ComboFace>();
        if (cf != null) cf.SetAnchor(dummy.gameObject);
    }
}
