using System;
using System.Collections.Generic;
using Photon.Pun;
using UnityEngine;

/// Per-player resources: health and mana (the "player resource"). Owner is authoritative; others receive
/// the values via the PhotonView (add this to Observed Components). Anyone can damage/heal via RPC to the owner.
public class PlayerStats : MonoBehaviourPun, IPunObservable
{
    public static readonly List<PlayerStats> All = new List<PlayerStats>();

    public float maxHealth = 100f, maxMana = 100f, manaRegenPerSecond = 5f, respawnDelay = 5f;
    public float Health { get; private set; }
    public float Mana { get; private set; }
    public event Action Died;

    void Awake() { Health = maxHealth; Mana = maxMana; }
    void OnEnable() { All.Add(this); }
    void OnDisable() { All.Remove(this); }

    void Update()
    {
        if (photonView.IsMine && Mana < maxMana) Mana = Mathf.Min(maxMana, Mana + manaRegenPerSecond * Time.deltaTime);
    }

    public bool TrySpendMana(float cost)
    {
        if (!photonView.IsMine || Mana < cost) return false;
        Mana -= cost;
        return true;
    }

    public void Heal(float amount) { photonView.RPC(nameof(RPC_ApplyDelta), photonView.Owner, amount); }
    public void Damage(float amount) { photonView.RPC(nameof(RPC_ApplyDelta), photonView.Owner, -amount); }

    [PunRPC]
    void RPC_ApplyDelta(float delta)      // runs on the owner only
    {
        bool wasAlive = Health > 0f;
        Health = Mathf.Clamp(Health + delta, 0f, maxHealth);
        if (wasAlive && Health <= 0f) { Died?.Invoke(); Invoke(nameof(Respawn), respawnDelay); }
    }

    void Respawn() { Health = maxHealth; Mana = maxMana; }

    public void OnPhotonSerializeView(PhotonStream s, PhotonMessageInfo info)
    {
        if (s.IsWriting) { s.SendNext(Health); s.SendNext(Mana); }
        else { Health = (float)s.ReceiveNext(); Mana = (float)s.ReceiveNext(); }
    }
}
