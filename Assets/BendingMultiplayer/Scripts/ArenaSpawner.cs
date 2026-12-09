using System;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>
/// Arena scene. Decides each player's seat (0/1, by actor number), moves the LOCAL rig to that seat and
/// spawns the networked avatar there. If you already have an avatar spawner, merge this into it.
/// </summary>
public class ArenaSpawner : MonoBehaviour
{
    public static ArenaSpawner Instance { get; private set; }

    [Tooltip("Name of your existing networked avatar prefab (must be in a Resources folder).")]
    public string avatarPrefabName = "NetworkedPlayer";
    [Tooltip("Index = seat. Place them facing each other, on the floor.")]
    public Transform[] spawnPoints;
    [Tooltip("Root of the local XR rig. Auto-found from VRThumbstickLocomotion if empty.")]
    public Transform localRig;
    public CharacterController rigCharacterController;   // optional, disabled while teleporting

    private void Awake()
    {
        Instance = this;
        if (localRig == null)
        {
            // The thumbstick locomotion moves the rig root, so that is the object to teleport.
            VRThumbstickLocomotion loco = FindFirstObjectByType<VRThumbstickLocomotion>();
            if (loco != null)
            {
                localRig = loco.transform;
            }
        }
    }

    private void Start()
    {
        if (!PhotonNetwork.InRoom)
        {
            return;
        }

        Player[] sorted = PhotonNetwork.PlayerList;
        Array.Sort(sorted, (a, b) => a.ActorNumber.CompareTo(b.ActorNumber));
        int seat = Mathf.Max(0, Array.FindIndex(sorted, p => p.IsLocal));

        Transform sp = spawnPoints[Mathf.Clamp(seat, 0, spawnPoints.Length - 1)];
        TeleportToSeat(seat);
        PhotonNetwork.Instantiate(avatarPrefabName, sp.position, sp.rotation);

        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable
        {
            { MatchKeys.Seat, seat },
            { MatchKeys.InArena, true },
            { MatchKeys.Ready, false }
        });
    }

    public void TeleportToSeat(int seat)
    {
        if (localRig == null || spawnPoints == null || spawnPoints.Length == 0)
        {
            return;
        }

        Transform sp = spawnPoints[Mathf.Clamp(seat, 0, spawnPoints.Length - 1)];
        Transform head = LocalRigReferences.Instance != null && LocalRigReferences.Instance.head != null
            ? LocalRigReferences.Instance.head
            : (Camera.main != null ? Camera.main.transform : null);

        bool ccWasEnabled = rigCharacterController != null && rigCharacterController.enabled;
        if (rigCharacterController != null)
        {
            rigCharacterController.enabled = false;
        }

        if (head != null)
        {
            // Rotate around the head so the player keeps their room-scale position, then put the head on the spawn.
            float yawDelta = Mathf.DeltaAngle(head.eulerAngles.y, sp.eulerAngles.y);
            localRig.RotateAround(head.position, Vector3.up, yawDelta);

            Vector3 delta = sp.position - head.position;
            delta.y = sp.position.y - localRig.position.y;
            localRig.position += delta;
        }
        else
        {
            localRig.SetPositionAndRotation(sp.position, sp.rotation);
        }

        if (rigCharacterController != null)
        {
            rigCharacterController.enabled = ccWasEnabled;
        }
        Physics.SyncTransforms();
    }
}