using System;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public enum PlayerRole { Firebender, Waterbender, Earthbender, Airbender }

/// Scene object with a PhotonView. The master client hands every player a role (least-used first) and a team
/// (smallest first) when they join. The assigned player stores it in its own Player properties, so every
/// client can read RoleManager.GetRole(player) / GetTeam(player).
public class RoleManager : MonoBehaviourPunCallbacks
{
    [SerializeField] int teams = 2;
    readonly Dictionary<int, (int role, int team)> pending = new Dictionary<int, (int, int)>();

    public static PlayerRole? GetRole(Player p)
    {
        if (p != null && p.CustomProperties.TryGetValue(PropKeys.Role, out var o)) return (PlayerRole)Convert.ToInt32(o);
        return null;
    }

    public static int GetTeam(Player p)
    {
        if (p != null && p.CustomProperties.TryGetValue(PropKeys.Team, out var o)) return Convert.ToInt32(o);
        return -1;
    }

    public override void OnJoinedRoom() { AssignUnassigned(); }
    public override void OnPlayerEnteredRoom(Player newPlayer) { AssignUnassigned(); }
    public override void OnMasterClientSwitched(Player newMaster) { AssignUnassigned(); }
    public override void OnPlayerLeftRoom(Player otherPlayer) { pending.Remove(otherPlayer.ActorNumber); }

    void AssignUnassigned()
    {
        if (!PhotonNetwork.IsMasterClient) return;

        var roleCounts = new int[Enum.GetValues(typeof(PlayerRole)).Length];
        var teamCounts = new int[teams];
        var unassigned = new List<Player>();

        foreach (var p in PhotonNetwork.PlayerList)
        {
            var role = GetRole(p);
            if (role.HasValue)
            {
                pending.Remove(p.ActorNumber);
                roleCounts[(int)role.Value]++;
                int t = GetTeam(p); if (t >= 0 && t < teams) teamCounts[t]++;
            }
            else if (pending.TryGetValue(p.ActorNumber, out var pr)) { roleCounts[pr.role]++; teamCounts[pr.team]++; }
            else unassigned.Add(p);
        }

        foreach (var p in unassigned)
        {
            int r = ArgMin(roleCounts), t = ArgMin(teamCounts);
            roleCounts[r]++; teamCounts[t]++;
            pending[p.ActorNumber] = (r, t);
            photonView.RPC(nameof(RPC_Assign), p, r, t);
        }
    }

    [PunRPC]
    void RPC_Assign(int role, int team)     // runs on the assigned player's own client
    {
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { { PropKeys.Role, role }, { PropKeys.Team, team } });
    }

    static int ArgMin(int[] a)
    {
        int best = 0;
        for (int i = 1; i < a.Length; i++) if (a[i] < a[best]) best = i;
        return best;
    }
}
