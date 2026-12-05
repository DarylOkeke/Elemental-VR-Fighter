using System;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Team-shared "Essence" pool stored in Room custom properties (synced to everyone, incl. late joiners).
/// The MASTER CLIENT is the single authority: spend/add requests go to it by RPC, which avoids two players
/// overspending at the same moment. Needs a PhotonView on the same GameObject (scene object).
public class SharedResources : MonoBehaviourPunCallbacks
{
    public static SharedResources Instance { get; private set; }

    [SerializeField] int teams = 2;
    [SerializeField] float startingEssence = 100f;
    [SerializeField] float passiveRegenPerSecond = 1f;
    [SerializeField] TMP_Text hudText;                  // optional: shows the local player's team pool

    public event Action<int, float> Changed;            // (team, newValue)

    readonly Dictionary<int, Action<bool>> pending = new Dictionary<int, Action<bool>>();
    int nextRequestId;
    float regenTimer;

    static string Key(int team) => "essence_team" + team;

    void Awake() { Instance = this; }

    public float Get(int team)
    {
        var room = PhotonNetwork.CurrentRoom;
        if (room != null && room.CustomProperties.TryGetValue(Key(team), out var v)) return Convert.ToSingle(v);
        return startingEssence;
    }

    void Start() { if (PhotonNetwork.InRoom) { InitIfMaster(); RefreshHud(); } }   // scene can load after the room was joined
    public override void OnJoinedRoom() { InitIfMaster(); RefreshHud(); }
    public override void OnMasterClientSwitched(Player newMaster) { InitIfMaster(); }

    void InitIfMaster()
    {
        if (!PhotonNetwork.IsMasterClient) return;
        var props = new Hashtable();
        for (int t = 0; t < teams; t++)
            if (!PhotonNetwork.CurrentRoom.CustomProperties.ContainsKey(Key(t))) props[Key(t)] = startingEssence;
        if (props.Count > 0) PhotonNetwork.CurrentRoom.SetCustomProperties(props);
    }

    void Update()
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || passiveRegenPerSecond <= 0) return;
        regenTimer += Time.deltaTime;
        if (regenTimer < 1f) return;
        regenTimer = 0f;
        for (int t = 0; t < teams; t++) SetValue(t, Get(t) + passiveRegenPerSecond);
    }

    // ---------- public API (call from any client) ----------
    public void RequestSpend(int team, float amount, Action<bool> onResult)
    {
        int id = nextRequestId++;
        pending[id] = onResult;
        photonView.RPC(nameof(RPC_Spend), RpcTarget.MasterClient, team, amount, id);
    }

    public void RequestAdd(int team, float amount)
    {
        photonView.RPC(nameof(RPC_Add), RpcTarget.MasterClient, team, amount);
    }

    // ---------- master-side ----------
    [PunRPC]
    void RPC_Spend(int team, float amount, int requestId, PhotonMessageInfo info)
    {
        bool ok = Get(team) >= amount;
        if (ok) SetValue(team, Get(team) - amount);
        photonView.RPC(nameof(RPC_Result), info.Sender, requestId, ok);
    }

    [PunRPC]
    void RPC_Add(int team, float amount) { SetValue(team, Get(team) + amount); }

    [PunRPC]
    void RPC_Result(int requestId, bool ok)
    {
        if (pending.TryGetValue(requestId, out var cb)) { pending.Remove(requestId); cb?.Invoke(ok); }
    }

    void SetValue(int team, float value)
    {
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { Key(team), Mathf.Max(0f, value) } });
    }

    // ---------- change notifications ----------
    public override void OnRoomPropertiesUpdate(Hashtable changed)
    {
        for (int t = 0; t < teams; t++)
            if (changed.ContainsKey(Key(t))) Changed?.Invoke(t, Get(t));
        RefreshHud();
    }

    void RefreshHud()
    {
        if (!hudText || !PhotonNetwork.InRoom) return;
        int team = RoleManager.GetTeam(PhotonNetwork.LocalPlayer);
        hudText.text = team >= 0 ? $"Team {team + 1} Essence: {Get(team):0}" : "";
    }
}