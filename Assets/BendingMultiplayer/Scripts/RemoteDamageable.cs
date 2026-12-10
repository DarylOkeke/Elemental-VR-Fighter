using Photon.Pun;
using UnityEngine;

/// <summary>
/// Sits on a collider that belongs to ANOTHER player's avatar (hurtbox) or another player's shield proxy.
/// Your orbs/beams hit it like any IDamageable; it batches the damage and RPCs it to the owner of the PhotonView.
/// Never does anything for objects you own.
/// </summary>
public class RemoteDamageable : MonoBehaviour, IDamageable
{
    public bool countsAsDealt = true;
    const float FlushInterval = 0.1f;
    const float ImmediateThreshold = 3f; // big single hits go out right away, DoT ticks get batched

    PhotonView pv;
    float pending;
    ElementType pendingElement;
    float nextFlush;

    void Awake() { pv = GetComponentInParent<PhotonView>(); }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        if (pv == null || pv.IsMine || damage <= 0f) return;
        MatchManager m = MatchManager.Instance;
        if (m != null && !m.FightingNow) return; // nothing lands outside a live round
        pending += damage;
        pendingElement = element;
        if (countsAsDealt) MatchStats.DamageDealt += damage;
        if (damage >= ImmediateThreshold) Flush();
    }

    void Update()
    {
        if (pending > 0f && Time.time >= nextFlush) Flush();
    }

    void Flush()
    {
        if (pending <= 0f || pv == null || pv.Owner == null) { pending = 0f; return; }
        pv.RPC("RPC_RemoteDamage", pv.Owner, pending, (int)pendingElement, PhotonNetwork.LocalPlayer.ActorNumber);
        pending = 0f;
        nextFlush = Time.time + FlushInterval;
    }
}