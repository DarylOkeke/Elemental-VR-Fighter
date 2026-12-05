// Menu:  Bending > Avatars > Register Selected Avatar Models
// Select one or more Humanoid models (FBX or prefabs) in the Project window, then run it. It will:
//   - turn FBX models into prefabs,  - enable IK Pass on their Animator Controller (creates one if missing),
//   - add + auto-fill AvatarVariant (tintable renderers, head renderers), add placeholder hats and glasses,
//   - register them on the NetworkedPlayer prefab and on the lobby mirror + customization menu.
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil;

public static class BendingAvatarTools
{
    const string AvatarDir = "Assets/BendingMultiplayer/Avatars";

    [MenuItem("Bending/Avatars/Register Selected Avatar Models")]
    static void RegisterSelected()
    {
        var picks = Selection.objects.OfType<GameObject>().Where(EditorUtility.IsPersistent).ToList();
        if (picks.Count == 0)
        {
            EditorUtility.DisplayDialog("Register avatars", "Select one or more Humanoid avatar models (FBX or prefab) in the Project window first.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Warnings.Clear();
        var registered = new List<GameObject>();
        foreach (var pick in picks)
        {
            string path = PreparePrefab(pick);
            if (path != null && ProcessAvatar(path)) registered.Add(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        }

        if (registered.Count == 0) { Report("Register avatars", "No avatars were registered."); return; }

        UpdatePlayerPrefab(registered);
        UpdateLobbyScene(registered);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Report("Avatars registered", $"Registered {registered.Count} avatar(s): " + string.Join(", ", registered.Select(r => r.name)) +
               "\n\nPlaceholder hats/glasses were added; replace or reposition them on the avatar prefab whenever you like.");
    }

    static string PreparePrefab(GameObject pick)
    {
        var type = PrefabUtility.GetPrefabAssetType(pick);
        string path = AssetDatabase.GetAssetPath(pick);
        if (type == PrefabAssetType.Regular || type == PrefabAssetType.Variant) return path;
        if (type == PrefabAssetType.Model)
        {
            EnsureFolder(AvatarDir);
            string newPath = $"{AvatarDir}/Avatar_{pick.name}.prefab";
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(pick);
            PrefabUtility.SaveAsPrefabAsset(inst, newPath);
            Object.DestroyImmediate(inst);
            return newPath;
        }
        Warn($"'{pick.name}' is not a model or prefab; skipped.");
        return null;
    }

    static bool ProcessAvatar(string path)
    {
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var anim = root.GetComponentInChildren<Animator>(true);
            if (anim == null) { Warn($"{root.name}: no Animator found."); return false; }
            if (!anim.isHuman)
            {
                Warn($"{root.name}: rig is not Humanoid. Select the model, Rig tab, Animation Type = Humanoid, Apply, then run this again.");
                return false;
            }
            EnsureIkController(anim);
            var variant = Add(root, "AvatarVariant");
            if (variant == null) return false;
            FillVariant(variant, root, anim);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return true;
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    // ------------------------------------------------------------------ animator / IK pass
    static void EnsureIkController(Animator anim)
    {
        var ctrl = anim.runtimeAnimatorController as AnimatorController;
        if (ctrl == null)
        {
            if (anim.runtimeAnimatorController != null)
            {
                Warn($"{anim.name}: uses an animator override controller; enable 'IK Pass' on its base layer by hand.");
                return;
            }
            EnsureFolder(AvatarDir);
            string cpath = AvatarDir + "/AvatarIK.controller";
            ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(cpath) ?? AnimatorController.CreateAnimatorControllerAtPath(cpath);
            anim.runtimeAnimatorController = ctrl;
        }
        var layers = ctrl.layers;
        for (int i = 0; i < layers.Length; i++) layers[i].iKPass = true;
        ctrl.layers = layers;
        if (layers.Length > 0 && layers[0].stateMachine.states.Length == 0) layers[0].stateMachine.AddState("Idle");
        if (!ctrl.parameters.Any(p => p.name == "Speed")) ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
        EditorUtility.SetDirty(ctrl);
    }

    // ------------------------------------------------------------------ AvatarVariant autofill
    static bool Has(string s, params string[] keys) { foreach (var k in keys) if (s.Contains(k)) return true; return false; }

    static void FillVariant(Component variant, GameObject root, Animator anim)
    {
        var headBone = anim.GetBoneTransform(HumanBodyBones.Head);
        if (headBone != null)   // re-running: remove accessories from last time
            foreach (var n in new[] { "HatAnchor", "GlassesAnchor" })
            {
                var old = headBone.Find(n);
                if (old) Object.DestroyImmediate(old.gameObject);
            }

        var skin = new List<Renderer>(); var hair = new List<Renderer>(); var clothes = new List<Renderer>(); var head = new List<Renderer>();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true).Where(r => r is SkinnedMeshRenderer || r is MeshRenderer))
        {
            string n = (r.name + " " + string.Join(" ", r.sharedMaterials.Where(m => m).Select(m => m.name))).ToLowerInvariant();
            if (Has(n, "hair")) { hair.Add(r); head.Add(r); }
            else if (Has(n, "eye", "teeth", "mouth", "tongue", "glass", "hat", "helmet")) head.Add(r);
            else if (Has(n, "shirt", "cloth", "pants", "jacket", "shoe", "outfit", "dress", "trouser", "jeans")) clothes.Add(r);
            else { skin.Add(r); if (Has(n, "head", "face")) head.Add(r); }
        }

        var hats = new List<UnityEngine.Object>(); var glasses = new List<UnityEngine.Object>();
        Transform hatAnchor = null, glassesAnchor = null;
        if (headBone != null)
        {
            hatAnchor = MakeAnchor("HatAnchor", headBone, root.transform);
            glassesAnchor = MakeAnchor("GlassesAnchor", headBone, root.transform);
            var m1 = MakeMaterial("AccessoryA", new Color(0.7f, 0.15f, 0.15f));
            var m2 = MakeMaterial("AccessoryB", new Color(0.15f, 0.2f, 0.6f));
            var m3 = MakeMaterial("AccessoryC", new Color(0.1f, 0.1f, 0.1f));
            Vector3 up = root.transform.up, fwd = root.transform.forward;
            hats.Add(Accessory(PrimitiveType.Cylinder, "Hat_Top", hatAnchor, up * 0.30f, new Vector3(0.20f, 0.12f, 0.20f), m1));
            hats.Add(Accessory(PrimitiveType.Sphere, "Hat_Cap", hatAnchor, up * 0.20f, new Vector3(0.26f, 0.13f, 0.26f), m2));
            hats.Add(Accessory(PrimitiveType.Cube, "Hat_Block", hatAnchor, up * 0.27f, new Vector3(0.20f, 0.20f, 0.20f), m1));
            glasses.Add(Accessory(PrimitiveType.Cube, "Glasses_Bar", glassesAnchor, up * 0.09f + fwd * 0.10f, new Vector3(0.17f, 0.04f, 0.02f), m3));
            glasses.Add(Accessory(PrimitiveType.Cube, "Glasses_Visor", glassesAnchor, up * 0.09f + fwd * 0.10f, new Vector3(0.18f, 0.07f, 0.03f), m2));
            foreach (var a in hats.Concat(glasses)) head.AddRange(((GameObject)a).GetComponentsInChildren<Renderer>(true));
        }
        else Warn($"{root.name}: no Head bone found, so no placeholder hats/glasses were added.");

        SetRef(variant, "animator", anim);
        SetRefArray(variant, "skinRenderers", skin.Cast<UnityEngine.Object>().ToList());
        SetRefArray(variant, "hairRenderers", hair.Cast<UnityEngine.Object>().ToList());
        SetRefArray(variant, "clothesRenderers", clothes.Cast<UnityEngine.Object>().ToList());
        SetRefArray(variant, "headRenderers", head.Distinct().Cast<UnityEngine.Object>().ToList());
        SetRefArray(variant, "hats", hats);
        SetRefArray(variant, "glasses", glasses);
        SetRef(variant, "hatAnchor", hatAnchor);
        SetRef(variant, "glassesAnchor", glassesAnchor);
    }

    static Transform MakeAnchor(string name, Transform bone, Transform root)
    {
        var a = new GameObject(name).transform;
        a.SetParent(bone, false);
        a.position = bone.position;
        a.rotation = root.rotation;      // aligned with the model so primitives sit upright
        return a;
    }

    /// Creates a primitive whose WORLD size is worldSize no matter how the bone/FBX is scaled.
    static GameObject Accessory(PrimitiveType type, string name, Transform anchor, Vector3 worldOffset, Vector3 worldSize, Material mat)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        var col = g.GetComponent<Collider>();
        if (col) Object.DestroyImmediate(col);
        g.GetComponent<Renderer>().sharedMaterial = mat;
        g.transform.SetParent(anchor, false);
        g.transform.position = anchor.position + worldOffset;
        g.transform.rotation = anchor.rotation;
        var s = anchor.lossyScale;
        g.transform.localScale = new Vector3(worldSize.x / Mathf.Max(1e-5f, Mathf.Abs(s.x)),
                                             worldSize.y / Mathf.Max(1e-5f, Mathf.Abs(s.y)),
                                             worldSize.z / Mathf.Max(1e-5f, Mathf.Abs(s.z)));
        g.SetActive(false);
        return g;
    }

    // ------------------------------------------------------------------ register everywhere
    static void UpdatePlayerPrefab(List<GameObject> avatars)
    {
        string path = BendingSetup.ResDir + "/NetworkedPlayer.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
        {
            Warn("NetworkedPlayer prefab not found. Run Bending > 1. Build Everything first, then register avatars again.");
            return;
        }
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var app = root.GetComponent(FindType("AvatarAppearance"));
            var vt = FindType("AvatarVariant");
            SetRefArray(app, "variantPrefabs", avatars.Select(a => (UnityEngine.Object)a.GetComponent(vt)).ToList());
            foreach (var n in new[] { "Head", "LeftHand", "RightHand" })   // hide the placeholder shapes; colliders stay
            {
                var t = root.transform.Find(n);
                var r = t != null ? t.GetComponent<Renderer>() : null;
                if (r) r.enabled = false;
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    static void UpdateLobbyScene(List<GameObject> avatars)
    {
        if (!File.Exists(BendingSetup.LobbyScenePath))
        {
            Warn("LobbyScene not found; set the avatar list on the AvatarMirror by hand.");
            return;
        }
        var scene = EditorSceneManager.OpenScene(BendingSetup.LobbyScenePath, OpenSceneMode.Single);
        var vt = FindType("AvatarVariant");
        var variants = avatars.Select(a => (UnityEngine.Object)a.GetComponent(vt)).ToList();

        foreach (var o in Object.FindObjectsByType(FindType("AvatarAppearance"), FindObjectsSortMode.None))
            SetRefArray((Component)o, "variantPrefabs", variants);
        foreach (var o in Object.FindObjectsByType(FindType("AvatarCustomizationMenu"), FindObjectsSortMode.None))
        {
            SetInt((Component)o, "avatarCount", avatars.Count);
            SetInt((Component)o, "hatCount", 3);
            SetInt((Component)o, "glassesCount", 2);
        }
        EditorSceneManager.SaveScene(scene);
    }

    // ------------------------------------------------------------------ your own hats / glasses
    [MenuItem("Bending/Avatars/Add Selected Prefabs As Hats")]
    static void AddHats() { AddAccessories("hats", "HatAnchor", "Hat", "hatCount", new Vector3(0f, 0.12f, 0f)); }

    [MenuItem("Bending/Avatars/Add Selected Prefabs As Glasses")]
    static void AddGlasses() { AddAccessories("glasses", "GlassesAnchor", "Glasses", "glassesCount", new Vector3(0f, 0.08f, 0.09f)); }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { var f = FindDeep(c, name); if (f != null) return f; }
        return null;
    }

    /// Select hat/glasses prefabs (or models) in the Project window, then run. Each one is added to EVERY registered avatar
    /// under its HatAnchor/GlassesAnchor, put in the avatar's list, and the lobby menu's option count is updated.
    /// Adjust the position of the new child in the avatar prefab afterwards if it doesn't sit right.
    static void AddAccessories(string arrayField, string anchorName, string kind, string countField, Vector3 offset)
    {
        var picks = Selection.objects.OfType<GameObject>().Where(EditorUtility.IsPersistent).ToList();
        if (picks.Count == 0)
        {
            EditorUtility.DisplayDialog("Add " + kind + "s", "Select one or more " + kind.ToLower() + " prefabs in the Project window first.", "OK");
            return;
        }
        if (!AssetDatabase.IsValidFolder(AvatarDir))
        {
            EditorUtility.DisplayDialog("Add " + kind + "s", "No avatars are registered yet. Run Bending > Avatars > Register Selected Avatar Models first.", "OK");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        Warnings.Clear();
        var vt = FindType("AvatarVariant");
        int count = 0, avatars = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { AvatarDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var variant = root.GetComponent(vt);
                if (variant == null) continue;
                var anchor = FindDeep(root.transform, anchorName);
                if (anchor == null) { Warn($"{root.name}: no {anchorName} found (was it registered with this tool?)."); continue; }

                var so = new SerializedObject(variant);
                var arr = so.FindProperty(arrayField);
                var head = so.FindProperty("headRenderers");
                foreach (var pick in picks)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(pick, anchor);
                    inst.name = kind + "_" + pick.name;
                    inst.transform.position = anchor.position + root.transform.TransformDirection(offset);
                    inst.transform.rotation = root.transform.rotation;
                    inst.SetActive(false);
                    arr.arraySize++;
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = inst;
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    {
                        head.arraySize++;
                        head.GetArrayElementAtIndex(head.arraySize - 1).objectReferenceValue = r;
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                count = arr.arraySize;
                PrefabUtility.SaveAsPrefabAsset(root, path);
                avatars++;
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        if (avatars > 0 && File.Exists(BendingSetup.LobbyScenePath))
        {
            var scene = EditorSceneManager.OpenScene(BendingSetup.LobbyScenePath, OpenSceneMode.Single);
            foreach (var o in Object.FindObjectsByType(FindType("AvatarCustomizationMenu"), FindObjectsSortMode.None))
                SetInt((Component)o, countField, count);
            EditorSceneManager.SaveScene(scene);
        }
        AssetDatabase.SaveAssets();
        Report("Added " + kind.ToLower() + "s", $"Added {picks.Count} {kind.ToLower()}(s) to {avatars} avatar(s). The lobby menu now cycles through {count} option(s).\n" +
               "Running this twice adds the same item twice. Move/scale an item by editing the child under " + anchorName + " in the avatar prefab.");
    }
}
