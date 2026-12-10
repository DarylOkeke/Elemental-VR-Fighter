using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Safety net that mirrors spells even when the bending scripts never call SpellNet:
///  1) orb scripts named FireOrb*, WaterOrb*, EarthOrb*, AirOrb* (e.g. FireOrbMove) -> projectiles
///  2) any NEW root object (spawned since the last round mark) whose prefab is in the SpellVisualLibrary -> ultimates,
///     walls, beams and other effects
/// SpellNet ignores a transform that is already tracked, so nothing is mirrored twice. Added to the rig by FighterRig.
/// </summary>
public class SpellAutoTracker : MonoBehaviour
{
    public float interval = 0.25f;

    static readonly string[] Prefixes = { "Fire", "Water", "Earth", "Air" };
    readonly Dictionary<Type, int> typeToElement = new Dictionary<Type, int>(); // -1 = not an orb script
    float next;

    void Update()
    {
        if (Time.time < next || !SpellPurge.Ready) return;
        next = Time.time + interval;

        foreach (MonoBehaviour mb in FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            int e = Classify(mb.GetType());
            if (e < 0) continue;
            SpellNet.TrackProjectile(mb.transform, (ElementType)e);
        }

        if (SpellVisualLibrary.Instance == null) return;
        foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            if (!go.activeInHierarchy || !SpellPurge.IsNew(go)) continue;
            if (go.GetComponent<PhotonView>() != null || go.GetComponent<SpellProxy>() != null) continue;
            SpellNet.TrackVisual(go.transform, GuessElement(go.name));
        }
    }

    static ElementType GuessElement(string n)
    {
        foreach (string p in Prefixes)
        {
            ElementType parsed;
            if (n.StartsWith(p, StringComparison.OrdinalIgnoreCase) && Enum.TryParse(p, out parsed)) return parsed;
        }
        return ElementType.Air;
    }

    int Classify(Type t)
    {
        int cached;
        if (typeToElement.TryGetValue(t, out cached)) return cached;

        int result = -1;
        string n = t.Name;
        foreach (string p in Prefixes)
        {
            if (n.StartsWith(p + "Orb", StringComparison.Ordinal))
            {
                ElementType parsed;
                if (Enum.TryParse(p, out parsed)) result = (int)parsed;
                break;
            }
        }
        typeToElement[t] = result;
        return result;
    }
}