using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Lists XR simulator components (including hidden and DontDestroyOnLoad ones) and simulated input devices. XRI can
/// auto-create a simulator at scene load (Project Settings > XR Plug-in Management > XR Interaction Toolkit), so a second
/// one added by hand would give two simulators and two simulated HMDs.
/// </summary>
public static class ComboSimDiagnostics
{
    private static bool logged;

    private static bool IsMainSimulator(string typeName)
    {
        return typeName == "XRDeviceSimulator" || typeName == "XRInteractionSimulator";
    }

    /// <summary>Descriptions of every simulator-related component in memory, hidden ones included.</summary>
    public static List<string> FindSimulatorComponents(out int mainSimulators)
    {
        var found = new List<string>();
        mainSimulators = 0;
        foreach (MonoBehaviour m in Resources.FindObjectsOfTypeAll<MonoBehaviour>())
        {
            // Objects flagged DontSave (the menu-added simulator) and DontDestroyOnLoad objects report no valid scene, but they
            // are active; prefab assets have neither, so this skips assets and keeps every live object.
            if (m == null || !(m.gameObject.scene.IsValid() || m.gameObject.activeInHierarchy)) continue;
            string n = m.GetType().Name;
            bool main = IsMainSimulator(n);
            if (!main && n != "SimulatedDeviceLifecycleManager" && !n.StartsWith("XRDeviceSimulator") && !n.StartsWith("XRInteractionSimulator")) continue;
            if (main) mainSimulators++;
            found.Add(n + " on '" + m.gameObject.name + "' scene=" + m.gameObject.scene.name + " active=" + m.gameObject.activeInHierarchy +
                      " enabled=" + m.enabled + " hideFlags=" + m.gameObject.hideFlags);
        }
        return found;
    }

    public static int CountSimulatedHmds()
    {
        int n = 0;
        foreach (InputDevice d in InputSystem.devices)
            if (d.layout.Contains("Simulated") && d.layout.Contains("HMD")) n++;
        return n;
    }

    public static int CountSimulatedDevices()
    {
        int n = 0;
        foreach (InputDevice d in InputSystem.devices) if (d.layout.Contains("Simulated")) n++;
        return n;
    }

    public static string Describe()
    {
        int main;
        List<string> comps = FindSimulatorComponents(out main);
        var sb = new StringBuilder();
        sb.Append("XR simulator diagnostics: ").Append(main).Append(" simulator component(s), ")
          .Append(CountSimulatedHmds()).Append(" simulated HMD device(s), ").Append(CountSimulatedDevices()).Append(" simulated device(s) in total.");
        foreach (string c in comps) sb.Append("\n  component: ").Append(c);
        foreach (InputDevice d in InputSystem.devices)
            if (d.layout.Contains("Simulated")) sb.Append("\n  device: ").Append(d.layout).Append(" usages=[").Append(string.Join(",", d.usages)).Append("]");
        return sb.ToString();
    }

    /// <summary>Logs Describe() once per play session.</summary>
    public static void LogOnce()
    {
        if (logged) return;
        logged = true;
        Debug.Log(Describe());
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { logged = false; }
}
