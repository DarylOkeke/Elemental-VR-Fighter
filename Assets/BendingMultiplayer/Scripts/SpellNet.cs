using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Bridge between the (local-only) bending scripts and the network.
/// The bending code calls TrackProjectile / TrackShield / TrackZone when it spawns something;
/// SpellAutoTracker calls TrackProjectile / TrackVisual for anything it spots on its own.
/// We spawn a lightweight networked SpellProxy that mirrors it on the other clients.
/// A transform can only be tracked once, so nothing is ever mirrored twice.
/// </summary>
public static class SpellNet
{
    public const string PrefabName = "SpellProxy"; // must live in a Resources folder
    static bool warned;
    static readonly HashSet<Transform> tracked = new HashSet<Transform>();

    public static void TrackProjectile(Transform source, ElementType element)
    {
        if (!Claim(source)) return;
        Create(SpellProxy.Kind.Projectile, element, 0f, source, null, null, null, null);
    }

    public static void TrackShield(Transform source, ElementType element, object shield, Func<bool> hardened)
    {
        if (!Claim(source)) return;
        Create(SpellProxy.Kind.Shield, element, 0f, source, shield as IDamageable, hardened, null, null);
    }

    public static void TrackZone(Func<Vector3> position, Func<bool> alive, ElementType element, float radius)
    {
        if (UltNetSender.Active) return; // ultimates are mirrored for real by UltNet (no placeholder shapes)
        Create(SpellProxy.Kind.Zone, element, radius, null, null, null, position, alive);
    }

    /// <summary>Mirror any spawned effect (ultimates, walls, beams...) whose prefab is in the SpellVisualLibrary.</summary>
    public static void TrackVisual(Transform source, ElementType element)
    {
        if (source == null || SpellVisualLibrary.Find(SpellVisualLibrary.KeyOf(source.name)) == null) return;
        if (!Claim(source)) return;
        Create(SpellProxy.Kind.Visual, element, 0f, source, null, null, null, null);
    }

    /// <summary>Destroy every spell this client currently has in flight (round changes, etc).</summary>
    public static void ClearLocal() { SpellProxy.DestroyAllMine(); tracked.Clear(); UltNetSender.ClearAll(); }

    static bool Claim(Transform t)
    {
        if (t == null) return false;
        if (tracked.Count > 64) tracked.RemoveWhere(x => x == null);
        return tracked.Add(t);
    }

    static void Create(SpellProxy.Kind kind, ElementType element, float radius, Transform source,
                       IDamageable shield, Func<bool> hardened, Func<Vector3> zonePos, Func<bool> zoneAlive)
    {
        if (!PhotonNetwork.InRoom) return;
        if (Resources.Load<GameObject>(PrefabName) == null)
        {
            if (!warned) { warned = true; Debug.LogWarning("[SpellNet] 'SpellProxy' prefab not found in a Resources folder. Run Bending > Fight > 1. Build Fight Prefabs."); }
            return;
        }

        string key = source != null ? SpellVisualLibrary.KeyOf(source.name) : "";
        Vector3 pos = source != null ? source.position : (zonePos != null ? zonePos() : Vector3.zero);
        GameObject go = PhotonNetwork.Instantiate(PrefabName, pos, source != null ? source.rotation : Quaternion.identity, 0,
            new object[] { (int)kind, (int)element, radius, key });
        SpellProxy p = go != null ? go.GetComponent<SpellProxy>() : null;
        if (p != null) p.Bind(source, shield, hardened, zonePos, zoneAlive);
    }
}