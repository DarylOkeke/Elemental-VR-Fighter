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
            var found = Object.FindObjectsByType(lt);
            if (found.Length > 0) return ((Component)found[0]).gameObject;
        }
        var ot = FindType("XROrigin");
        if (ot != null)
        {
            var found = Object.FindObjectsByType(ot);
            if (found.Length > 0) return ((Component)found[0]).gameObject;
        }
        return null;
    }

    /// Wires the rig and adds RigHeightFix. Adds SimpleLocomotion ONLY if the scene has no XR Interaction Toolkit locomotion
    /// (and removes it if the toolkit's locomotion is there), so two movement systems never fight each other.
    public static void AddLocomotion(GameObject origin)
    {
        var lrrType = FindType("LocalRigReferences");
        if (lrrType == null || origin.GetComponent(lrrType) == null) BendingSetup.WireRig(origin);
        Add(origin, "RigHeightFix");        // removes doubled camera height, logs a rig check
        if (origin.GetComponent<CharacterController>() != null) Add(origin, "SimpleGravity");   // lands you if the toolkit gravity leaves you hovering

        var simpleType = FindType("SimpleLocomotion");
        if (HasXriLocomotion())
        {
            if (simpleType != null)
                foreach (var o in Object.FindObjectsByType(simpleType)) Object.DestroyImmediate(o);
            Debug.Log("[Bending] XR Interaction Toolkit locomotion found, so SimpleLocomotion was not used.");
            return;
        }

        var lrr = origin.GetComponent(lrrType);
        var so = new SerializedObject(lrr);
        var head = so.FindProperty("head")?.objectReferenceValue;
        var right = so.FindProperty("rightHand")?.objectReferenceValue;
        var loco = Add(origin, "SimpleLocomotion");
        SetRef(loco, "origin", origin.transform);
        SetRef(loco, "head", head);
        SetRef(loco, "aimHand", right);
    }

    static bool HasXriLocomotion()
    {
        foreach (var name in new[] { "LocomotionProvider", "LocomotionMediator", "GravityProvider", "TeleportationProvider" })
        {
            var t = FindType(name);
            if (t != null && Object.FindObjectsByType(t).Length > 0) return true;
        }
        return false;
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