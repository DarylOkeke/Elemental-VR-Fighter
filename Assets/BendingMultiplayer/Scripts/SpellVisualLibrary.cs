using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lookup table: prefab name -> the real prefab your bending scripts instantiate (fireballs, walls, ultimates...).
/// Built by Bending > Fight > 8 (or automatically by 7). Remote clients use it to show the SAME visuals,
/// not placeholder balls. Lives in a Resources folder so it is always in the build.
/// </summary>
public class SpellVisualLibrary : ScriptableObject
{
    [Serializable]
    public class Entry
    {
        public string key;
        public GameObject prefab;
    }

    public List<Entry> entries = new List<Entry>();

    static SpellVisualLibrary instance;
    static bool loaded;
    Dictionary<string, GameObject> map;

    public static SpellVisualLibrary Instance
    {
        get
        {
            if (!loaded) { loaded = true; instance = Resources.Load<SpellVisualLibrary>("SpellVisualLibrary"); }
            return instance;
        }
    }

    public static GameObject Find(string key)
    {
        SpellVisualLibrary lib = Instance;
        if (lib == null || string.IsNullOrEmpty(key)) return null;
        if (lib.map == null)
        {
            lib.map = new Dictionary<string, GameObject>();
            foreach (Entry e in lib.entries)
                if (e != null && e.prefab != null && !string.IsNullOrEmpty(e.key) && !lib.map.ContainsKey(e.key))
                    lib.map[e.key] = e.prefab;
        }
        GameObject p;
        return lib.map.TryGetValue(key, out p) ? p : null;
    }

    /// <summary>"FireOrb(Clone)" -> "FireOrb"</summary>
    public static string KeyOf(string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return "";
        int i = objectName.IndexOf("(Clone)", StringComparison.Ordinal);
        return (i >= 0 ? objectName.Substring(0, i) : objectName).Trim();
    }
}

/// <summary>Makes a visual-only copy of a spell prefab: all scripts, colliders and physics removed.</summary>
public static class SpellVisualClone
{
    static Transform holder;

    public static GameObject Make(GameObject prefab)
    {
        if (holder == null)
        {
            GameObject h = new GameObject("~SpellVisualHolder");
            h.SetActive(false); // anything parked here never runs Awake/OnEnable
            UnityEngine.Object.DontDestroyOnLoad(h);
            holder = h.transform;
        }

        GameObject inst = UnityEngine.Object.Instantiate(prefab, holder);
        inst.name = prefab.name + "(Visual)";

        // scripts that require other components go first, then the rest
        foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb != null && Attribute.IsDefined(mb.GetType(), typeof(RequireComponent), true)) UnityEngine.Object.DestroyImmediate(mb);
        foreach (MonoBehaviour mb in inst.GetComponentsInChildren<MonoBehaviour>(true))
            if (mb != null) UnityEngine.Object.DestroyImmediate(mb);
        foreach (Joint j in inst.GetComponentsInChildren<Joint>(true)) if (j != null) UnityEngine.Object.DestroyImmediate(j);
        foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) if (c != null) UnityEngine.Object.DestroyImmediate(c);
        foreach (Rigidbody r in inst.GetComponentsInChildren<Rigidbody>(true)) if (r != null) UnityEngine.Object.DestroyImmediate(r);
        foreach (AudioSource a in inst.GetComponentsInChildren<AudioSource>(true)) if (a != null) UnityEngine.Object.DestroyImmediate(a);
        foreach (Light l in inst.GetComponentsInChildren<Light>(true)) if (l != null) l.shadows = LightShadows.None;

        bool hasVisual = inst.GetComponentsInChildren<Renderer>(true).Length > 0 ||
                         inst.GetComponentsInChildren<ParticleSystem>(true).Length > 0;
        if (!hasVisual) { UnityEngine.Object.Destroy(inst); return null; }
        return inst;
    }

    /// <summary>Call after the clone is parented into the live hierarchy.</summary>
    public static void Begin(GameObject inst)
    {
        foreach (ParticleSystem ps in inst.GetComponentsInChildren<ParticleSystem>(true))
            if (ps != null) ps.Play(true);
    }
}
