using System;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// One row in the "pick a lobby" list. Prefab = Button + TMP_Text.
public class RoomListItem : MonoBehaviour
{
    [SerializeField] TMP_Text label;
    [SerializeField] Button button;

    public void Setup(RoomInfo info, Action<string> onJoin)
    {
        string host = "?";
        if (info.CustomProperties != null && info.CustomProperties.TryGetValue("host", out var h)) host = h.ToString();
        label.text = $"{host}'s lobby   {info.PlayerCount}/{info.MaxPlayers}";
        button.interactable = info.PlayerCount < info.MaxPlayers;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(() => onJoin(info.Name));
    }
}
