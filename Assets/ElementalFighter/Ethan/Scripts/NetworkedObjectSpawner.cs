using System;
using Photon.Pun;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// Host spawns the shared grabbable props ONCE as "room objects" (they survive their creator leaving).
/// Each prefab needs: PhotonView, PhotonTransformView, Rigidbody, XRGrabInteractable, NetworkedGrabbable,
/// and must live in a Resources folder. 13+ total objects = max points for "Networked Object Content".
public class NetworkedObjectSpawner : MonoBehaviour
{
    [Serializable] public class Entry { public string resourceName; public int count = 1; }

    [SerializeField] Entry[] entries;
    [SerializeField] Transform center;
    [SerializeField] int columns = 5;
    [SerializeField] float spacing = 0.5f;
    [SerializeField] float height = 1.0f;

    const string Flag = "objectsSpawned";

    public void SpawnIfNeeded()
    {
        if (!PhotonNetwork.IsMasterClient) return;
        var room = PhotonNetwork.CurrentRoom;
        if (room.CustomProperties.ContainsKey(Flag)) return;      // a previous host already did it

        int i = 0;
        foreach (var e in entries)
            for (int c = 0; c < e.count; c++)
            {
                int row = i / columns, col = i % columns;
                Vector3 offset = new Vector3((col - (columns - 1) * 0.5f) * spacing, height, row * spacing);
                Vector3 pos = (center ? center.position : transform.position) + offset;
                PhotonNetwork.InstantiateRoomObject(e.resourceName, pos, Quaternion.identity);
                i++;
            }
        room.SetCustomProperties(new Hashtable { { Flag, true } });
    }
}
