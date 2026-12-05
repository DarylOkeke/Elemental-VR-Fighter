// Menu:  Bending > 4. Add Locomotion + Move Table Closer (both scenes)
//  - adds SimpleLocomotion (smooth move, snap turn, teleport arc) to the XR Origin in LobbyScene and GameScene
//  - in GameScene, moves the table / prop spawn point / spawn points close together so props are reachable
// Safe to run more than once.
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using static BendingEditorUtil;

public static class BendingLocomotionTools
{
    [MenuItem("Bending/4. Add Locomotion + Move Table Closer (both scenes)")]
    static void Run()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Warnings.Clear();
        int done = 0;

        foreach (var path in new[] { BendingSetup.LobbyScenePath, BendingSetup.GameScenePath })
        {
            if (!File.Exists(path)) { Warn($"{path} not found; run Bending > 1. Build Everything first."); continue; }
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var rig = FindRigRoot();
            if (rig == null) Warn($"No XR Origin found in {Path.GetFileName(path)}.");
            else { AddLocomotion(rig); done++; }
            if (path == BendingSetup.GameScenePath) MoveTable();
            EditorSceneManager.SaveScene(scene);
        }
        Report("Locomotion added", $"Updated {done} scene(s).\n\nIn the headset: left stick = move, right stick left/right = snap turn, " +
               "hold right stick forward = teleport arc, release to teleport.");
    }

    public static GameObject FindRigRoot()
    {
        var lt = FindType("LocalRigReferences");
        if (lt != null)
        {
            var found = Object.FindObjectsByType(lt, FindObjectsSortMode.None);
            if (found.Length > 0) return ((Component)found[0]).gameObject;
        }
        var ot = FindType("XROrigin");
        if (ot != null)
        {
            var found = Object.FindObjectsByType(ot, FindObjectsSortMode.None);
            if (found.Length > 0) return ((Component)found[0]).gameObject;
        }
        return null;
    }

    /// Adds SimpleLocomotion to the given XR Origin and fills in its references.
    public static void AddLocomotion(GameObject origin)
    {
        var lrrType = FindType("LocalRigReferences");
        if (lrrType == null || origin.GetComponent(lrrType) == null) BendingSetup.WireRig(origin);
        var lrr = origin.GetComponent(lrrType);

        var so = new SerializedObject(lrr);
        var head = so.FindProperty("head")?.objectReferenceValue;
        var right = so.FindProperty("rightHand")?.objectReferenceValue;

        Add(origin, "RigHeightFix");        // removes doubled camera height, logs a rig check
        var loco = Add(origin, "SimpleLocomotion");
        SetRef(loco, "origin", origin.transform);
        SetRef(loco, "head", head);
        SetRef(loco, "aimHand", right);

        // warn if the rig already moves by itself, since both would apply
        foreach (var name in new[] { "LocomotionProvider", "TeleportationProvider" })
        {
            var t = FindType(name);
            if (t == null) continue;
            var existing = Object.FindObjectsByType(t, FindObjectsSortMode.None);
            if (existing.Length > 0)
                Warn($"The XR rig already has {existing.Length} '{name}' component(s). You'll get double movement; disable those or SimpleLocomotion.");
        }
    }

    static void MoveTable()
    {
        Move("PropTable", new Vector3(0f, 0.4f, 1.3f));
        Move("PropSpawnCenter", new Vector3(0f, 0.85f, 0.8f));
        Move("SpawnPoint1", new Vector3(-1.0f, 0f, 0f));
        Move("SpawnPoint2", new Vector3(1.0f, 0f, 0f));
        Move("SpawnPoint3", new Vector3(-0.4f, 0f, -0.5f));
        Move("SpawnPoint4", new Vector3(0.4f, 0f, -0.5f));
    }

    static void Move(string name, Vector3 position)
    {
        var g = GameObject.Find(name);
        if (g) g.transform.position = position;
        else Warn($"'{name}' not found in GameScene; move it by hand.");
    }
}
