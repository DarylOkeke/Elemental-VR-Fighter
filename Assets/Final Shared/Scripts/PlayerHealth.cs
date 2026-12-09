using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// <summary>
/// On the networked avatar prefab (add the component to the PhotonView's Observed Components).
/// The OWNER is authoritative for its own health. Attackers detect hits locally on the opponent's
/// RemotePlayerHitbox and send the damage here via RPC.
/// </summary>
public class PlayerHealth : MonoBehaviourPun, IPunObservable
{
    public static readonly List<PlayerHealth> All = new List<PlayerHealth>();
    public static PlayerHealth Local { get; private set; }

    public float maxHealth = 100f;

    /// <summary>Set by abilities that grant invincibility (see AirUltimateInvincibilityBarrier patch).</summary>
    public bool Invulnerable { get; set; }
    public float Health { get; private set; }
    public float DamageTakenThisMatch { get; private set; }
    public bool IsDead => dead;

    private bool accepting;
    private bool dead;

    private void OnEnable()
    {
        Health = maxHealth;
        All.Add(this);
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (Local == this)
        {
            Local = null;
        }
    }

    private void Start()
    {
        if (photonView.IsMine)
        {
            Local = this;
        }
    }

    public void SetAcceptingDamage(bool value)
    {
        accepting = value;
    }

    public void ResetForRound()
    {
        Health = maxHealth;
        dead = false;
        Invulnerable = false;
    }

    /// <summary>Called on the ATTACKER's client (any non-owner copy of this avatar).</summary>
    public void SendDamageToOwner(float amount, ElementType element)
    {
        if (photonView.IsMine || amount <= 0f)
        {
            return;
        }
        photonView.RPC(nameof(RPC_TakeDamage), photonView.Owner, amount, (int)element);
    }

    [PunRPC]
    private void RPC_TakeDamage(float amount, int element)
    {
        if (!photonView.IsMine || !accepting || dead || Invulnerable || amount <= 0f)
        {
            return;
        }

        float applied = Mathf.Min(amount, Health);
        Health -= applied;
        DamageTakenThisMatch += applied;

        if (Health <= 0.001f)
        {
            Health = 0f;
            dead = true;
            accepting = false;
            if (MatchManager.Instance != null)
            {
                MatchManager.Instance.ReportLocalDeath();
            }
        }
    }

    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting)
        {
            stream.SendNext(Health);
        }
        else
        {
            Health = (float)stream.ReceiveNext();
        }
    }
}
