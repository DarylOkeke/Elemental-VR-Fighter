using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

/// <summary>
/// Lobby scene, in the room view. Master loads the arena once the room has exactly two players and both
/// have picked an element. Rooms must be created with MaxPlayers = 2.
/// </summary>
public class LobbyMatchStarter : MonoBehaviourPunCallbacks
{
    public string arenaSceneName = "Arena";
    public bool autoStartWhenReady = true;

    private bool started;

    private void Awake()
    {
        // Clients follow the master's LoadLevel automatically.
        PhotonNetwork.AutomaticallySyncScene = true;
    }

    public override void OnJoinedRoom() => TryAutoStart();
    public override void OnPlayerEnteredRoom(Player newPlayer) => TryAutoStart();
    public override void OnPlayerPropertiesUpdate(Player target, ExitGames.Client.Photon.Hashtable changedProps) => TryAutoStart();

    public bool CanStart()
    {
        Room room = PhotonNetwork.CurrentRoom;
        if (room == null || !PhotonNetwork.IsMasterClient || room.PlayerCount != 2)
        {
            return false;
        }

        Player[] players = PhotonNetwork.PlayerList;
        for (int i = 0; i < players.Length; i++)
        {
            if (!MatchKeys.HasElement(players[i]))
            {
                return false;
            }
        }
        return true;
    }

    private void TryAutoStart()
    {
        if (autoStartWhenReady && CanStart())
        {
            StartMatch();
        }
    }

    /// <summary>Wire to a "Start" button if you prefer a manual start.</summary>
    public void StartMatch()
    {
        if (started || !CanStart())
        {
            return;
        }

        started = true;
        PhotonNetwork.CurrentRoom.IsOpen = false;
        PhotonNetwork.CurrentRoom.IsVisible = false;
        PhotonNetwork.LoadLevel(arenaSceneName);
    }
}
