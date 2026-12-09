using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Lobby scene. Hook the public methods to world-space UI buttons or XRSimpleInteractable "select" events.
///   Host button         -> HostLobby()
///   Quick join button   -> JoinRandom()
///   Room list           -> filled automatically, each row calls JoinSelected(roomName)
public class LobbyManager : MonoBehaviourPunCallbacks
{
    [SerializeField] string gameSceneName = "GameScene";
    [SerializeField] byte maxPlayers = 8;
    [SerializeField] string gameVersion = "1";
    [SerializeField] TMP_Text statusText;
    [SerializeField] Transform roomListParent;
    [SerializeField] RoomListItem roomListItemPrefab;
    [SerializeField] TMP_Text emptyListText;

    readonly Dictionary<string, RoomInfo> rooms = new Dictionary<string, RoomInfo>();

    void Start()
    {
        AvatarProfile.Load();
        PhotonNetwork.AutomaticallySyncScene = true;          // clients follow the host's LoadLevel
        if (string.IsNullOrEmpty(PhotonNetwork.NickName))
            PhotonNetwork.NickName = "Bender" + Random.Range(1000, 9999);

        if (PhotonNetwork.InRoom) { PhotonNetwork.LeaveRoom(); SetStatus("Returning to lobby..."); }
        else if (PhotonNetwork.IsConnectedAndReady) { PhotonNetwork.JoinLobby(); }
        else
        {
            PhotonNetwork.GameVersion = gameVersion;
            if (PhotonNetwork.AuthValues == null || string.IsNullOrEmpty(PhotonNetwork.AuthValues.UserId))
                PhotonNetwork.AuthValues = new AuthenticationValues(System.Guid.NewGuid().ToString());   // fresh id every run: no 'already joined' clashes
            PhotonNetwork.ConnectUsingSettings();
            SetStatus("Connecting...");
        }
        Rebuild();
    }

    // ---------- UI entry points ----------
    public void HostLobby()
    {
        if (!PhotonNetwork.IsConnectedAndReady) { SetStatus("Not connected yet."); return; }
        var opts = new RoomOptions
        {
            MaxPlayers = maxPlayers,
            IsOpen = true,
            IsVisible = true,
            CustomRoomProperties = new Hashtable { { "host", PhotonNetwork.NickName } },
            CustomRoomPropertiesForLobby = new[] { "host" }      // makes "host" visible in the room list
        };
        PhotonNetwork.CreateRoom($"{PhotonNetwork.NickName}-{Random.Range(100, 999)}", opts);
        SetStatus("Creating lobby...");
    }

    public void JoinRandom()
    {
        if (!PhotonNetwork.IsConnectedAndReady) { SetStatus("Not connected yet."); return; }
        PhotonNetwork.JoinRandomRoom();
        SetStatus("Looking for a lobby...");
    }

    public void JoinSelected(string roomName)
    {
        if (!PhotonNetwork.IsConnectedAndReady) return;
        PhotonNetwork.JoinRoom(roomName);
        SetStatus($"Joining {roomName}...");
    }

    // ---------- Photon callbacks ----------
    public override void OnConnectedToMaster() { PhotonNetwork.JoinLobby(); }
    public override void OnJoinedLobby() { SetStatus("Connected. Host a lobby or pick one."); }
    public override void OnLeftLobby() { rooms.Clear(); Rebuild(); }
    public override void OnDisconnected(DisconnectCause cause) { SetStatus("Disconnected: " + cause); }
    public override void OnJoinRandomFailed(short code, string msg) { SetStatus("No open lobbies. Host one!"); }
    public override void OnJoinRoomFailed(short code, string msg) { SetStatus("Could not join: " + msg); }
    public override void OnCreateRoomFailed(short code, string msg) { SetStatus("Could not host: " + msg); }

    public override void OnRoomListUpdate(List<RoomInfo> list)
    {
        foreach (var r in list)
        {
            if (r.RemovedFromList || !r.IsOpen || !r.IsVisible || r.PlayerCount == 0) rooms.Remove(r.Name);
            else rooms[r.Name] = r;
        }
        Rebuild();
    }

    // [FighterMatch] LobbyMatchStarter loads the arena once 2 players are in the room and both picked an element.
    // This script only shows the waiting status (the original LoadLevel call was removed on purpose).
    public override void OnJoinedRoom() { UpdateRoomStatus(); }
    public override void OnPlayerEnteredRoom(Player newPlayer) { UpdateRoomStatus(); }
    public override void OnPlayerLeftRoom(Player otherPlayer) { UpdateRoomStatus(); }

    void UpdateRoomStatus()
    {
        if (!PhotonNetwork.InRoom) return;
        int count = PhotonNetwork.CurrentRoom.PlayerCount;
        if (count < 2) SetStatus("Lobby ready. Pick your element and wait for an opponent...");
        else SetStatus("Opponent found. Starting once you both picked an element...");
    }

    // ---------- helpers ----------
    void Rebuild()
    {
        if (!roomListParent || !roomListItemPrefab) return;
        foreach (Transform c in roomListParent) Destroy(c.gameObject);
        foreach (var r in rooms.Values) Instantiate(roomListItemPrefab, roomListParent).Setup(r, JoinSelected);
        if (emptyListText) emptyListText.gameObject.SetActive(rooms.Count == 0);
    }

    void SetStatus(string s) { if (statusText) statusText.text = s; Debug.Log("[Lobby] " + s); }
}