using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// One-line hooks for the spell scripts. Each call spawns a lightweight network replica that mirrors a
/// LOCAL spell object to the other player. All calls are no-ops when you are not in a Photon room, so the
/// bending scenes keep working stand-alone.
/// Prefab required: Resources/SpellReplica (PhotonView + NetSpellReplica, see README).
/// </summary>
public static class SpellNet
{
    public const string ReplicaPrefabName = "SpellReplica";

    private static readonly List<NetSpellReplica> mine = new List<NetSpellReplica>();

    private static bool Online => PhotonNetwork.InRoom;

    /// <summary>Orb in hand, in flight, ... follows the orb's transform (position + scale) until it is destroyed.</summary>
    public static void TrackProjectile(Transform source, ElementType element)
    {
        if (!Online || source == null) return;
        Spawn(ReplicaKind.Projectile, element, 0f)?.BindTransform(source);
    }

    /// <summary>Wall / shield. 'real' receives the damage that the opponent's attacks do to the replica.</summary>
    public static void TrackShield(Transform source, ElementType element, IDamageable real, Func<bool> hardened = null)
    {
        if (!Online || source == null) return;
        Spawn(ReplicaKind.Shield, element, 0f)?.BindShield(source, real, hardened);
    }

    /// <summary>Ultimate damage area (thunder / tornado / rock beam impact). Shown to the opponent as a telegraph.</summary>
    public static void TrackZone(Func<Vector3> position, Func<bool> alive, ElementType element, float radius)
    {
        if (!Online || position == null || alive == null) return;
        Spawn(ReplicaKind.Zone, element, radius)?.BindZone(position, alive);
    }

    public static void ClearMine()
    {
        for (int i = mine.Count - 1; i >= 0; i--)
        {
            if (mine[i] != null && mine[i].photonView.IsMine)
            {
                PhotonNetwork.Destroy(mine[i].gameObject);
            }
        }
        mine.Clear();
    }

    internal static void Forget(NetSpellReplica replica)
    {
        mine.Remove(replica);
    }

    private static NetSpellReplica Spawn(ReplicaKind kind, ElementType element, float radius)
    {
        GameObject go = PhotonNetwork.Instantiate(
            ReplicaPrefabName, Vector3.zero, Quaternion.identity, 0,
            new object[] { (int)kind, (int)element, radius });

        if (go == null)
        {
            return null;   // prefab missing - PUN already logged the error
        }

        NetSpellReplica replica = go.GetComponent<NetSpellReplica>();
        if (replica != null)
        {
            mine.Add(replica);
        }
        return replica;
    }
}
