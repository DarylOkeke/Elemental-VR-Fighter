using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// Networked fighter health. Lives on the NetworkedPlayer prefab. The OWNER is authoritative for its own health:
/// attackers resolve hits locally and send damage here via RemoteDamageable -> RPC_RemoteDamage.
/// Also provides PlayerHealth.Local / Invulnerable which the Air ultimate barrier expects.
/// </summary>
public class PlayerHealth : MonoBehaviourPun, IPunObservable
{
    public static PlayerHealth Local { get; private set; }
    public static readonly List<PlayerHealth> All = new List<PlayerHealth>();

    public float maxHealth = 100f;
    public bool Invulnerable;
    public float spawnProtection = 1f;

    public float Current { get; private set; }
    public bool IsAlive { get { return Current > 0f; } }

    public event Action<float, ElementType> Damaged; // owner only
    public event Action Died;                        // owner only

    void Awake() { Current = maxHealth; }
    void OnEnable() { All.Add(this); if (photonView.IsMine) Local = this; }
    void Start() { if (photonView.IsMine) Local = this; }
    void OnDisable() { All.Remove(this); if (Local == this) Local = null; }

    public void ResetForRound()
    {
        if (!photonView.IsMine) return;
        Current = maxHealth;
        Invulnerable = false;
    }

    [PunRPC]
    void RPC_RemoteDamage(float amount, int element, int attackerActor)
    {
        if (!photonView.IsMine || Invulnerable || !IsAlive) return;
        MatchManager m = MatchManager.Instance;
        if (m != null && !m.FightingNow) return; // no damage during warm-up / countdown / between rounds
        if (m != null && m.StateAge < spawnProtection) return; // 1s grace at the start of every round

        Current = Mathf.Max(0f, Current - amount);
        if (Damaged != null) Damaged(amount, (ElementType)element);
        if (Current <= 0f)
        {
            if (Died != null) Died();
            if (m != null) m.ReportDeath();
        }
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting) stream.SendNext(Current);
        else Current = (float)stream.ReceiveNext();
    }
}