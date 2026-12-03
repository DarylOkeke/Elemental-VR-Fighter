using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// One-shot builder for the three level scenes and the door prefab (Tools > Suhaas > Build level scenes and door).
/// Each level scene is a copy of ComboTest.unity with a new environment, a Level object and one door; ComboTest itself is
/// never modified. Re-running it rebuilds the level scenes from the current ComboTest.
/// </summary>
public static class ComboLevelBuilder
{
    private const string Root = "Assets/ElementalFighter/Suhaas/";
    private const string MatFolder = Root + "Prefabs/Materials/";
    private const string DoorPrefabPath = Root + "Prefabs/Suhaas_Door.prefab";
    private const string SourceScene = Root + "Scenes/ComboTest.unity";

    /// <summary>Door position in the player rig's local space (x right, z forward).</summary>
    public static Vector3 DoorLocal = new Vector3(4.6f, 0f, 5.5f);

    [MenuItem("Tools/Suhaas/Build level scenes and door")]
    public static void BuildAll()
    {
        Directory.CreateDirectory(MatFolder);
        GameObject door = BuildDoorPrefab();
        for (int level = 1; level <= 3; level++) BuildLevel(level, door);
        Debug.Log("Level scenes and door built.");
    }

    // ---------------------------------------------------------------- objectives (part 6B)

    private static void WriteObjectives(SerializedObject so, int level)
    {
        ComboObjective[] defs = ComboObjective.Defaults(level);
        SerializedProperty arr = so.FindProperty("objectives");
        arr.arraySize = defs.Length;
        for (int i = 0; i < defs.Length; i++)
        {
            SerializedProperty e = arr.GetArrayElementAtIndex(i);
            e.FindPropertyRelative("label").stringValue = defs[i].label;
            e.FindPropertyRelative("stat").enumValueIndex = (int)defs[i].stat;
            e.FindPropertyRelative("compare").enumValueIndex = (int)defs[i].compare;
            e.FindPropertyRelative("target").floatValue = defs[i].target;
            e.FindPropertyRelative("points").intValue = defs[i].points;
            e.FindPropertyRelative("valueLabel").stringValue = defs[i].valueLabel;
        }
    }

    /// <summary>Writes the default bonus objectives into the Level object of each level scene (nothing else is touched).</summary>
    [MenuItem("Tools/Suhaas/Apply default objectives to level scenes")]
    public static void ApplyObjectivesToScenes()
    {
        Scene keep = SceneManager.GetActiveScene();
        for (int level = 1; level <= 3; level++)
        {
            string path = Root + "Scenes/" + new[] { "Level1_Embers", "Level2_Tides", "Level3_Storm" }[level - 1] + ".unity";
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            foreach (GameObject g in scene.GetRootGameObjects())
            {
                var lc = g.GetComponent<ComboLevelController>();
                if (lc == null) continue;
                var so = new SerializedObject(lc);
                WriteObjectives(so, level);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            EditorSceneManager.CloseScene(scene, true);
        }
        if (keep.IsValid()) SceneManager.SetActiveScene(keep);
        Debug.Log("Default objectives written to the three level scenes.");
    }

    // ---------------------------------------------------------------- materials

    private static Shader LitShader() { return Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"); }
    private static Shader UnlitShader() { return Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"); }

    private static Material Mat(string name, Color c, Color? emission = null, bool transparent = false, bool unlit = false)
    {
        string path = MatFolder + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(unlit ? UnlitShader() : LitShader()); AssetDatabase.CreateAsset(m, path); }
        m.shader = unlit ? UnlitShader() : LitShader();
        m.SetColor("_BaseColor", c);
        m.color = c;
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.25f);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static GameObject Prim(PrimitiveType t, string name, Transform parent, Vector3 localPos, Vector3 localScale, Material m, bool keepCollider = false)
    {
        var go = GameObject.CreatePrimitive(t);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = localScale;
        if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<Renderer>().sharedMaterial = m;
        return go;
    }

    // ---------------------------------------------------------------- door prefab

    private static GameObject BuildDoorPrefab()
    {
        Material wall = Mat("Door_Wall", new Color(0.22f, 0.22f, 0.26f));
        Material trim = Mat("Door_Trim", new Color(0.75f, 0.62f, 0.25f));
        Material panel = Mat("Door_Panel", new Color(0.12f, 0.13f, 0.17f));
        Material light = Mat("Door_Light", new Color(1f, 0.15f, 0.1f), new Color(1f, 0.15f, 0.1f) * 2.5f);
        Material glow = Mat("Door_Glow", new Color(0.2f, 1f, 0.35f, 0f), null, true, true);

        var root = new GameObject("Suhaas_Door");
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.15f, 0f);
        col.size = new Vector3(1.3f, 2.3f, 0.5f);

        Prim(PrimitiveType.Cube, "WallLeft", root.transform, new Vector3(-0.95f, 1.35f, 0f), new Vector3(0.7f, 2.7f, 0.3f), wall);
        Prim(PrimitiveType.Cube, "WallRight", root.transform, new Vector3(0.95f, 1.35f, 0f), new Vector3(0.7f, 2.7f, 0.3f), wall);
        Prim(PrimitiveType.Cube, "WallTop", root.transform, new Vector3(0f, 2.45f, 0f), new Vector3(1.2f, 0.5f, 0.3f), wall);
        Prim(PrimitiveType.Cube, "TrimLeft", root.transform, new Vector3(-0.64f, 1.125f, -0.17f), new Vector3(0.08f, 2.25f, 0.06f), trim);
        Prim(PrimitiveType.Cube, "TrimRight", root.transform, new Vector3(0.64f, 1.125f, -0.17f), new Vector3(0.08f, 2.25f, 0.06f), trim);
        Prim(PrimitiveType.Cube, "TrimTop", root.transform, new Vector3(0f, 2.24f, -0.17f), new Vector3(1.36f, 0.08f, 0.06f), trim);
        GameObject pl = Prim(PrimitiveType.Cube, "PanelLeft", root.transform, new Vector3(-0.3f, 1.1f, 0f), new Vector3(0.6f, 2.2f, 0.08f), panel);
        GameObject pr = Prim(PrimitiveType.Cube, "PanelRight", root.transform, new Vector3(0.3f, 1.1f, 0f), new Vector3(0.6f, 2.2f, 0.08f), panel);
        GameObject gl = Prim(PrimitiveType.Quad, "Glow", root.transform, new Vector3(0f, 1.1f, 0.1f), new Vector3(1.2f, 2.2f, 1f), glow);
        GameObject st = Prim(PrimitiveType.Sphere, "StatusLight", root.transform, new Vector3(-0.5f, 2.45f, -0.17f), Vector3.one * 0.14f, light);

        var d = root.AddComponent<ComboDoor>();
        var so = new SerializedObject(d);
        so.FindProperty("panelLeft").objectReferenceValue = pl.transform;
        so.FindProperty("panelRight").objectReferenceValue = pr.transform;
        so.FindProperty("statusLight").objectReferenceValue = st.GetComponent<Renderer>();
        so.FindProperty("glow").objectReferenceValue = gl.GetComponent<Renderer>();
        so.FindProperty("useCollider").objectReferenceValue = col;
        so.ApplyModifiedPropertiesWithoutUndo();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, DoorPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // ---------------------------------------------------------------- level scenes

    private struct Look
    {
        public string sceneName, levelName, subtitle;
        public int goal, requireSeq, chart;
        public bool lures;
        public Color floor, background, ambient, light;
    }

    private static void BuildLevel(int level, GameObject doorPrefab)
    {
        Look[] looks =
        {
            new Look { sceneName = "Level1_Embers", levelName = "Embers", subtitle = "Theme: Fire and the ultimate", goal = 2, requireSeq = 0, chart = -1, lures = false,
                floor = new Color(0.30f, 0.07f, 0.04f), background = new Color(0.14f, 0.03f, 0.02f), ambient = new Color(0.45f, 0.2f, 0.12f), light = new Color(1f, 0.62f, 0.4f) },
            new Look { sceneName = "Level2_Tides", levelName = "Tides", subtitle = "Theme: Water and Earth", goal = 4, requireSeq = 0, chart = 0, lures = true,
                floor = new Color(0.05f, 0.34f, 0.36f), background = new Color(0.02f, 0.13f, 0.17f), ambient = new Color(0.2f, 0.45f, 0.5f), light = new Color(0.75f, 0.92f, 1f) },
            new Look { sceneName = "Level3_Storm", levelName = "Storm", subtitle = "Theme: Air and sequences", goal = 5, requireSeq = 1, chart = 1, lures = true,
                floor = new Color(0.07f, 0.06f, 0.11f), background = new Color(0.05f, 0.04f, 0.1f), ambient = new Color(0.25f, 0.22f, 0.38f), light = new Color(0.62f, 0.58f, 0.95f) }
        };
        Look lk = looks[level - 1];
        string dst = Root + "Scenes/" + lk.sceneName + ".unity";
        if (AssetDatabase.LoadAssetAtPath<Object>(dst) != null) AssetDatabase.DeleteAsset(dst);
        AssetDatabase.CopyAsset(SourceScene, dst);
        // additive: the open scene (ComboTest) is never touched or saved, so no "save changes?" dialog
        Scene scene = EditorSceneManager.OpenScene(dst, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);   // RenderSettings below belong to the active scene

        GameObject rigGo = RootNamed(scene, "Daryl_MovementRig");
        Transform rig = rigGo.transform;

        // look: floor material, camera background, ambient, fog, light colour
        GameObject floor = RootNamed(scene, "Floor");
        if (floor != null) floor.GetComponent<Renderer>().sharedMaterial = Mat("Level" + level + "_Floor", lk.floor);
        Camera cam = rigGo.GetComponentInChildren<Camera>(true);
        if (cam != null) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = lk.background; }
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = lk.ambient;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = lk.background;
        RenderSettings.fogDensity = 0.015f;
        GameObject dl = RootNamed(scene, "Directional Light");
        if (dl != null) dl.GetComponent<Light>().color = lk.light;

        var props = new GameObject("LevelProps").transform;
        SceneManager.MoveGameObjectToScene(props.gameObject, scene);
        if (level == 1) BuildEmbers(props, rig);
        else if (level == 2) BuildTides(props, rig);
        else BuildStorm(props, rig);

        // door: scene root at the rig-local position, front (-Z) facing the player
        var door = (GameObject)PrefabUtility.InstantiatePrefab(doorPrefab, scene);
        door.name = "Door";
        door.transform.position = rig.TransformPoint(DoorLocal);
        door.transform.rotation = rig.rotation * Quaternion.LookRotation(new Vector3(DoorLocal.x, 0f, DoorLocal.z));

        // level object
        var levelGo = new GameObject("Level");
        SceneManager.MoveGameObjectToScene(levelGo, scene);
        var lc = levelGo.AddComponent<ComboLevelController>();
        var so = new SerializedObject(lc);
        SerializedProperty d = so.FindProperty("def");
        d.FindPropertyRelative("levelIndex").intValue = level;
        d.FindPropertyRelative("levelName").stringValue = lk.levelName;
        d.FindPropertyRelative("subtitle").stringValue = lk.subtitle;
        d.FindPropertyRelative("goalClearedCount").intValue = lk.goal;
        d.FindPropertyRelative("requireSequences").intValue = lk.requireSeq;
        d.FindPropertyRelative("nextScenePath").stringValue = level < 3 ? Root + "Scenes/" + looks[level].sceneName + ".unity" : "";
        so.FindProperty("door").objectReferenceValue = door.GetComponent<ComboDoor>();
        so.FindProperty("chartIndex").intValue = lk.chart;
        so.FindProperty("luresEnabled").boolValue = lk.lures;
        WriteObjectives(so, level);
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        EditorSceneManager.CloseScene(scene, true);
    }

    private static GameObject RootNamed(Scene scene, string name)
    {
        foreach (GameObject g in scene.GetRootGameObjects()) if (g.name == name) return g;
        return null;
    }

    private static Vector3 W(Transform rig, float x, float y, float z) { return rig.TransformPoint(new Vector3(x, y, z)); }

    private static void BuildEmbers(Transform props, Transform rig)
    {
        Material stone = Mat("Embers_Stone", new Color(0.16f, 0.07f, 0.05f));
        Material fire = Mat("Embers_Fire", new Color(1f, 0.45f, 0.1f), new Color(1f, 0.4f, 0.08f) * 3f);
        Vector3[] spots = { new Vector3(-6f, 0f, 3f), new Vector3(-6.5f, 0f, 9f), new Vector3(-2.6f, 0f, 12f), new Vector3(2.6f, 0f, 12f), new Vector3(8f, 0f, 3f), new Vector3(-8f, 0f, -2f) };
        int i = 0;
        foreach (Vector3 s in spots)
        {
            var b = new GameObject("Brazier" + (++i)).transform;
            b.SetParent(props, false);
            b.position = W(rig, s.x, 0f, s.z);
            Prim(PrimitiveType.Cylinder, "Stand", b, new Vector3(0f, 0.45f, 0f), new Vector3(0.18f, 0.45f, 0.18f), stone);
            Prim(PrimitiveType.Cylinder, "Bowl", b, new Vector3(0f, 0.95f, 0f), new Vector3(0.6f, 0.08f, 0.6f), stone);
            Prim(PrimitiveType.Sphere, "Flame", b, new Vector3(0f, 1.15f, 0f), new Vector3(0.45f, 0.5f, 0.45f), fire);
            var lg = new GameObject("FireLight");
            lg.transform.SetParent(b, false);
            lg.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(1f, 0.5f, 0.2f); l.range = 6f; l.intensity = 1.5f;
        }
    }

    private static void BuildTides(Transform props, Transform rig)
    {
        Material pool = Mat("Tides_Pool", new Color(0.1f, 0.55f, 0.75f, 0.55f), new Color(0.05f, 0.25f, 0.35f), true);
        Material pillar = Mat("Tides_Pillar", new Color(0.3f, 0.7f, 1f, 0.35f), new Color(0.1f, 0.3f, 0.5f), true);
        Prim(PrimitiveType.Cylinder, "Pool", props, rig.TransformPoint(new Vector3(-10f, 0.02f, 8f)), new Vector3(5f, 0.01f, 5f), pool);
        Vector3[] spots = { new Vector3(-7.5f, 0f, 6f), new Vector3(-11f, 0f, 12f), new Vector3(9f, 0f, 6f), new Vector3(2.5f, 0f, 15f), new Vector3(-9f, 0f, 0f) };
        int i = 0;
        foreach (Vector3 s in spots)
            Prim(PrimitiveType.Cylinder, "Pillar" + (++i), props, W(rig, s.x, 1.75f, s.z), new Vector3(0.9f, 1.75f, 0.9f), pillar);
    }

    private static void BuildStorm(Transform props, Transform rig)
    {
        Material stone = Mat("Storm_Stone", new Color(0.1f, 0.09f, 0.15f));
        Material bolt = Mat("Storm_Bolt", new Color(0.7f, 0.8f, 1f), new Color(0.55f, 0.65f, 1f) * 3.5f);
        Vector3 centre = new Vector3(0f, 0f, 3f);
        float radius = 11f;
        for (int k = 0; k < 10; k++)
        {
            float a = (18f + 36f * k) * Mathf.Deg2Rad;
            if (k == 1) continue;   // 54 degrees: directly behind the door
            Vector3 p = centre + new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius);
            Vector3 inward = new Vector3(-Mathf.Sin(a), 0f, -Mathf.Cos(a));
            Prim(PrimitiveType.Cube, "StormPillar" + k, props, W(rig, p.x, 4f, p.z), new Vector3(1f, 8f, 1f), stone);
            Vector3 q = p + inward * 0.55f;
            Prim(PrimitiveType.Cube, "Lightning" + k, props, W(rig, q.x, 4f, q.z), new Vector3(0.12f, 7f, 0.12f), bolt);
        }
        // a few emissive streaks on the floor
        for (int k = 0; k < 4; k++)
        {
            float a = (100f + 55f * k) * Mathf.Deg2Rad;
            Vector3 p = centre + new Vector3(Mathf.Sin(a) * 7.5f, 0f, Mathf.Cos(a) * 7.5f);
            GameObject s = Prim(PrimitiveType.Cube, "Streak" + k, props, W(rig, p.x, 0.02f, p.z), new Vector3(0.1f, 0.02f, 2.2f), bolt);
            s.transform.rotation = Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f);
        }
    }
}
