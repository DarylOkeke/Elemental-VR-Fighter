using System;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Bridge between the (local-only) bending scripts and the network.
/// The bending code calls TrackProjectile / TrackShield / TrackZone when it spawns something;
/// we spawn a lightweight networked SpellProxy that mirrors it on the other clients and (for shields)
/// forwards incoming damage back to the real shield.
/// NOTE: if your teammates already have a SpellNet.cs, keep ONE of them (delete this or merge).
/// </summary>
public static class SpellNet
{
    public const string PrefabName = "SpellProxy"; // must live in a Resources folder
    static bool warned;

    public static void TrackProjectile(Transform source, ElementType element)
    {
        Create(SpellProxy.Kind.Projectile, element, 0f, source, null, null, null, null);
    }

    public static void TrackShield(Transform source, ElementType element, object shield, Func<bool> hardened)
    {
        Create(SpellProxy.Kind.Shield, element, 0f, source, shield as IDamageable, hardened, null, null);
    }

    public static void TrackZone(Func<Vector3> position, Func<bool> alive, ElementType element, float radius)
    {
        Create(SpellProxy.Kind.Zone, element, radius, null, null, null, position, alive);
    }

    /// <summary>Destroy every spell this client currently has in flight (round changes, etc).</summary>
    public static void ClearLocal() { SpellProxy.DestroyAllMine(); }

    static void Create(SpellProxy.Kind kind, ElementType element, float radius, Transform source,
                       IDamageable shield, Func<bool> hardened, Func<Vector3> zonePos, Func<bool> zoneAlive)
    {
        if (!PhotonNetwork.InRoom) return;
        if (Resources.Load<GameObject>(PrefabName) == null)
        {
            if (!warned) { warned = true; Debug.LogWarning("[SpellNet] 'SpellProxy' prefab not found in a Resources folder. Run Bending > Fight > 1. Build Fight Prefabs."); }
            return;
        }

        Vector3 pos = source != null ? source.position : (zonePos != null ? zonePos() : Vector3.zero);
        GameObject go = PhotonNetwork.Instantiate(PrefabName, pos, Quaternion.identity, 0,
            new object[] { (int)kind, (int)element, radius });
        SpellProxy p = go != null ? go.GetComponent<SpellProxy>() : null;
        if (p != null) p.Bind(source, shield, hardened, zonePos, zoneAlive);
    }
}
