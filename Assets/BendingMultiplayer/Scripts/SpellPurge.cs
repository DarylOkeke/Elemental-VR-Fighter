using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Round reset for your OWN spells. Remembers which root objects existed, and at round boundaries destroys any
/// spell-looking root object that appeared since (ultimates, tornadoes, walls, beams...), then resets the ultimate
/// state flags. Without this, an ultimate cast last round keeps hurting people after the next round starts.
/// Skips inactive objects (pools), anything with a PhotonView, cameras, canvases and objects with no visuals/colliders.
/// </summary>
public static class SpellPurge
{
    static readonly HashSet<GameObject> baseline = new HashSet<GameObject>(); // object references, no instance IDs needed
    public static bool Ready { get; private set; }

    // The baseline is static and survives scene loads, but the rig can too. After going back to the lobby and
    // joining again, the new arena's root objects were all "not in the baseline", so the next round purge
    // destroyed the whole arena. Forget the baseline whenever a scene is loaded; the match re-marks it.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Hook()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;
        baseline.Clear();
        Ready = false;
    }

    public static void Mark()
    {
        baseline.Clear();
        foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects()) baseline.Add(go);
        Ready = true;
    }

    public static bool IsNew(GameObject root) { return Ready && !baseline.Contains(root); }

    public static void Purge()
    {
        if (Ready)
        {
            StringBuilder sb = new StringBuilder();
            foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (baseline.Contains(go)) continue;
                if (!go.activeInHierarchy) continue;
                if (go.GetComponentInChildren<PhotonView>(true) != null) continue;
                if (go.GetComponentInChildren<Camera>(true) != null || go.GetComponentInChildren<AudioListener>(true) != null) continue;
                if (go.GetComponentInChildren<Canvas>(true) != null) continue;
                if (!LooksLikeSpell(go)) continue;
                sb.Append(go.name).Append("  ");
                UnityEngine.Object.Destroy(go);
            }
            if (sb.Length > 0) Debug.Log("[SpellPurge] removed leftover spell objects: " + sb);
        }
        Mark();
        ResetUltimateState();
    }

    static bool LooksLikeSpell(GameObject go)
    {
        return go.GetComponentInChildren<ParticleSystem>(true) != null ||
               go.GetComponentInChildren<Collider>(true) != null ||
               go.GetComponentInChildren<Rigidbody>(true) != null ||
               go.GetComponentInChildren<Light>(true) != null ||
               go.GetComponentInChildren<LineRenderer>(true) != null ||
               go.GetComponentInChildren<TrailRenderer>(true) != null ||
               go.GetComponentInChildren<Renderer>(true) != null;
    }

    /// <summary>Clears the static "an ultimate is running / bending disabled" flags if they got stuck.</summary>
    static void ResetUltimateState()
    {
        Type t = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            t = a.GetType("UltimateState");
            if (t != null) break;
        }
        if (t == null) return;

        const BindingFlags F = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        foreach (string name in new[] { "ForceReset", "ResetAll", "Reset", "Clear", "EndUltimate" })
        {
            MethodInfo mi = t.GetMethod(name, F, null, Type.EmptyTypes, null);
            if (mi == null) continue;
            try { mi.Invoke(null, null); } catch (Exception) { }
        }
        MethodInfo sb = t.GetMethod("SetBendingDisabled", F, null, new[] { typeof(bool) }, null);
        if (sb != null) { try { sb.Invoke(null, new object[] { false }); } catch (Exception) { } }
    }
}