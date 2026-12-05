using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

public enum PlayerRole { Firebender, Waterbender, Earthbender, Airbender }

/// Gives the LOCAL player a role and a team the moment it is in a room and this scene is running.
/// It is based on your actor number (1st player = Firebender, 2nd = Waterbender, 3rd = Earthbender, 4th = Airbender, then it repeats),
/// so it needs no messages between players and still works when the game scene loads AFTER you joined the room in the lobby.
///   teams = 2 : players alternate teams (fireballs hurt the other team)
///   teams = 1 : everyone is on one team (use this to test Heal with only two players)
public class RoleManager : MonoBehaviourPunCallbacks
{
    [SerializeField] int teams = 2;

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

    void Start() { if (PhotonNetwork.InRoom) AssignSelf(); }
    public override void OnJoinedRoom() { AssignSelf(); }

    void AssignSelf()
    {
        var me = PhotonNetwork.LocalPlayer;
        int index = Mathf.Max(0, me.ActorNumber - 1);
        int role = index % Enum.GetValues(typeof(PlayerRole)).Length;
        int team = index % Mathf.Max(1, teams);
        me.SetCustomProperties(new Hashtable { { PropKeys.Role, role }, { PropKeys.Team, team } });
    }
}