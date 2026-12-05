// Menu:  Bending > 6. Check Scripts + Find Missing Script References
// Finds the two usual reasons for "The referenced script (Unknown) on this Behaviour is missing!":
//   1) a script file is missing, misnamed ("Foo (1).cs"), duplicated, or its class doesn't match the file name
//   2) a prefab or scene still points at an OLD copy of a script (happens when a script is deleted and re-imported,
//      because that gives it a new GUID)
// If it reports anything, fix the files, then run Bending > 1. Build Everything to rebuild prefabs + scenes.
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil;

public static class BendingDiagnostics
{
    static readonly string[] Expected =
    {
        "LobbyManager", "RoomListItem", "GameSceneManager", "NetworkedObjectSpawner", "NetworkedGrabbable", "NetworkedAvatar",
        "HumanoidAvatarIK", "AvatarVariant", "AvatarAppearance", "AvatarCustomizationMenu", "VoiceSetup", "ProximityChat",
        "PlayerStats", "SharedResources", "RoleManager", "RoleAbilities", "NetworkedProjectile", "LocalRigReferences",
        "SimpleLocomotion", "SimpleMirror", "PreviewStandIn", "PlayerHUD", "RigHeightFix"
    };

    [MenuItem("Bending/6. Check Scripts + Find Missing Script References")]
    static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var sb = new StringBuilder();
        int problems = 0;

        // 1) script files
        foreach (var name in Expected)
        {
            var paths = AssetDatabase.FindAssets("t:MonoScript " + name)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.StartsWith("Assets/") && Path.GetFileNameWithoutExtension(p) == name).ToList();
            if (paths.Count == 0) { sb.AppendLine($"- {name}.cs NOT FOUND (missing or misnamed)"); problems++; continue; }
            if (paths.Count > 1) { sb.AppendLine($"- {name}.cs exists {paths.Count} times: {string.Join(", ", paths)}"); problems++; }
            var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(paths[0]);
            if (ms == null || ms.GetClass() == null) { sb.AppendLine($"- {paths[0]}: no usable class (compile error, or class name != file name)"); problems++; }
        }

        foreach (var f in Directory.GetFiles("Assets", "*.cs", SearchOption.AllDirectories))
        {
            if (f.Contains("Photon") || f.Contains("Samples")) continue;
            string n = Path.GetFileNameWithoutExtension(f);
            if (n.Contains(" (") || n.ToLowerInvariant().Contains("copy")) { sb.AppendLine($"- suspicious copy of a script: {f}"); problems++; }
        }

        // 2) prefabs
        foreach (var folder in new[] { "Assets/Resources", "Assets/BendingMultiplayer" })
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var root = PrefabUtility.LoadPrefabContents(path);
                int missing = CountMissing(root);
                PrefabUtility.UnloadPrefabContents(root);
                if (missing > 0) { sb.AppendLine($"- prefab {path}: {missing} missing script(s)"); problems++; }
            }
        }

        // 3) scenes
        foreach (var path in new[] { BendingSetup.LobbyScenePath, BendingSetup.GameScenePath })
        {
            if (!File.Exists(path)) continue;
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int missing = scene.GetRootGameObjects().Sum(CountMissing);
            if (missing > 0) { sb.AppendLine($"- scene {Path.GetFileName(path)}: {missing} missing script(s)"); problems++; }
        }

        string text = sb.ToString();
        Debug.Log("[Bending] Script check:\n" + (problems == 0 ? "No problems found." : text));
        string shown = text.Length > 1400 ? text.Substring(0, 1400) + "\n...(full list in the Console)" : text;
        EditorUtility.DisplayDialog("Script check",
            problems == 0
                ? "No problems found. All scripts exist and no prefab or scene has a missing script."
                : $"{problems} problem(s):\n\n{shown}\n\nFix the script files first (right names, no duplicates), then run Bending > 1. Build Everything, then register your avatars again.",
            "OK");
    }

    static int CountMissing(GameObject root)
    {
        int n = 0;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            n += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
        return n;
    }
}
