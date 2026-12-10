using Photon.Pun;
using UnityEngine;

/// <summary>
/// Non-trigger capsule that follows the avatar's head down to the arena floor.
/// Disabled for the local player so none of your own spells can ever hit you.
/// </summary>
[RequireComponent(typeof(CapsuleCollider))]
public class FighterHurtbox : MonoBehaviour
{
    public float radius = 0.28f;
    public float headMargin = 0.15f;

    NetworkedAvatar avatar;
    CapsuleCollider cap;
    PhotonView pv;

    void Awake()
    {
        avatar = GetComponentInParent<NetworkedAvatar>();
        pv = GetComponentInParent<PhotonView>();
        cap = GetComponent<CapsuleCollider>();
        cap.direction = 1;
        cap.isTrigger = false;
    }

    void Start()
    {
        if (pv != null && pv.IsMine) cap.enabled = false;
    }

    void LateUpdate()
    {
        if (!cap.enabled || avatar == null || avatar.head == null) return;
        Vector3 h = avatar.head.position;
        float bottom = MatchManager.FloorY;
        float top = h.y + headMargin;
        float height = Mathf.Max(radius * 2.2f, top - bottom);
        transform.SetPositionAndRotation(new Vector3(h.x, (top + bottom) * 0.5f, h.z), Quaternion.identity);
        cap.radius = radius;
        cap.height = height;
        cap.center = Vector3.zero;
    }
}
