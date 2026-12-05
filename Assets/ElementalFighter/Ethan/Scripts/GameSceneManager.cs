using Photon.Pun;
using UnityEngine;
using UnityEngine.SceneManagement;

/// Game scene. Spawns the local player's networked avatar and (host only) the shared grabbable props.
public class GameSceneManager : MonoBehaviourPunCallbacks
{
    [SerializeField] string playerPrefabName = "NetworkedPlayer";   // must be in a Resources folder
    [SerializeField] string lobbySceneName = "LobbyScene";
    [SerializeField] Transform[] spawnPoints;
    [SerializeField] NetworkedObjectSpawner objectSpawner;

    bool begun;

    void Start()
    {
        if (PhotonNetwork.InRoom) Begin();
        else if (!PhotonNetwork.IsConnected)
        {   // pressed Play directly in this scene: run offline so you can test without the lobby
            PhotonNetwork.OfflineMode = true;
            PhotonNetwork.CreateRoom("OfflineTest");
        }
    }

    public override void OnJoinedRoom() { Begin(); }

    void Begin()
    {
        if (begun) return;
        begun = true;

        AvatarProfile.Load();
        AvatarProfile.Push();    // make sure our chosen look is on our Player properties before others see us

        Transform sp = spawnPoints != null && spawnPoints.Length > 0
            ? spawnPoints[(PhotonNetwork.LocalPlayer.ActorNumber - 1) % spawnPoints.Length]
            : transform;

        var rig = LocalRigReferences.Instance;
        if (rig) rig.transform.SetPositionAndRotation(sp.position, sp.rotation);

        PhotonNetwork.Instantiate(playerPrefabName, sp.position, sp.rotation);
        if (objectSpawner) objectSpawner.SpawnIfNeeded();
    }

    public void LeaveToLobby() { PhotonNetwork.LeaveRoom(); }
    public override void OnLeftRoom() { SceneManager.LoadScene(lobbySceneName); }
}
