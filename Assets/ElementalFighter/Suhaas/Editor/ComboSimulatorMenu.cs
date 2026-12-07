using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Testing aid: Tools > Suhaas > Add XR Simulator to open scene. Instantiates the XR Device Simulator sample prefab into
/// the open scene with DontSave hide flags, so it is never written to ComboTest.unity. Refuses when a simulator already
/// exists (XRI can auto-create one at scene load), because two simulators fight over the simulated devices.
/// The sample (Assets/Samples/...) is local only: Package Manager > XR Interaction Toolkit > Samples > XR Device Simulator.
/// </summary>
public static class ComboSimulatorMenu
{
    private const string ObjectName = "XR Device Simulator (testing, not saved)";

    // Objects flagged DontSave survive Play mode transitions, and so can the simulator's devices (XRSimulatedHMD,
    // XRSimulatedController stay registered). The next session then has two simulators / two simulated HMDs and the
    // camera follows a stale one. Remove both whenever Play mode starts or ends.
    [InitializeOnLoadMethod]
    private static void RegisterPlayModeCleanup()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
            {
                DestroySimulatorObjects();
                RemoveSimulatedDevices("play mode changed");
            }
        };
    }

    private static void DestroySimulatorObjects()
    {
        foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go == null || EditorUtility.IsPersistent(go) || go.name != ObjectName) continue;
            Debug.Log("Removed leftover '" + ObjectName + "'.");
            Object.DestroyImmediate(go);
        }
    }

    private static int RemoveSimulatedDevices(string why)
    {
        var stale = new List<InputDevice>();
        foreach (InputDevice d in InputSystem.devices) if (d.layout.Contains("Simulated")) stale.Add(d);
        foreach (InputDevice d in stale) InputSystem.RemoveDevice(d);
        if (stale.Count > 0) Debug.Log("Removed " + stale.Count + " leftover simulated XR device(s) (" + why + ").");
        return stale.Count;
    }

    [MenuItem("Tools/Suhaas/Add XR Simulator to open scene")]
    private static void AddSimulator()
    {
        if (!EditorApplication.isPlaying)
        {
            Debug.Log("Enter Play mode first, then use Tools > Suhaas > Add XR Simulator to open scene (the simulator only matters while playing, and an object added in edit mode would survive into the next play session).");
            return;
        }
        int main;
        List<string> existing = ComboSimDiagnostics.FindSimulatorComponents(out main);
        // simulated devices without any simulator component are leftovers: remove them instead of refusing
        if (main == 0 && GameObject.Find(ObjectName) == null) RemoveSimulatedDevices("no simulator component exists");
        if (main > 0 || ComboSimDiagnostics.CountSimulatedHmds() > 0 || GameObject.Find(ObjectName) != null)
        {
            Debug.Log("Not adding another XR simulator: " + main + " simulator component(s) and " + ComboSimDiagnostics.CountSimulatedHmds() +
                      " simulated HMD(s) already exist. XRI creates one automatically at scene load when Project Settings > XR Plug-in Management > " +
                      "XR Interaction Toolkit > 'Automatically instantiate simulator prefab' is on, and two simulators fight over the devices " +
                      "(camera below the floor, dead UI).\n" + ComboSimDiagnostics.Describe());
            return;
        }

        GameObject prefab = FindSimulatorPrefab();
        if (prefab == null)
        {
            EditorUtility.DisplayDialog("XR Device Simulator not found",
                "Import the sample first:\nWindow > Package Manager > XR Interaction Toolkit > Samples > XR Device Simulator > Import.\n" +
                "It lands in Assets/Samples (local only, do not commit it).", "OK");
            return;
        }

        GameObject go = Object.Instantiate(prefab);
        go.name = ObjectName;
        // never saved with the scene (and gone after the next scene load / play-mode stop)
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.hideFlags |= HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            foreach (Component c in t.GetComponents<Component>()) if (c != null) c.hideFlags |= HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        }
        Selection.activeGameObject = go;
        Debug.Log("Added '" + ObjectName + "' (not saved with the scene). Hold Shift = left controller, Space = right controller, mouse moves it; right mouse button = head.");
    }

    [MenuItem("Tools/Suhaas/Log XR simulator diagnostics")]
    private static void LogDiagnostics()
    {
        Debug.Log(ComboSimDiagnostics.Describe());
    }

    private static GameObject FindSimulatorPrefab()
    {
        foreach (string guid in AssetDatabase.FindAssets("\"XR Device Simulator\" t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith("/XR Device Simulator.prefab")) return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }
}
