using Photon.Pun;
using UnityEngine;

/// Root of the NetworkedPlayer prefab. Owner copies the XR rig's head + hands into the avatar targets and
/// streams them (position + rotation); everyone else smooths toward the received values.
/// The prefab root stays at identity-ish; children head/leftHand/rightHand are driven in WORLD space.
[DefaultExecutionOrder(-100)]
public class NetworkedAvatar : MonoBehaviourPun, IPunObservable
{
    public Transform head, leftHand, rightHand;
    [SerializeField] float smoothing = 18f;

    Vector3 hp, lp, rp;
    Quaternion hr = Quaternion.identity, lr = Quaternion.identity, rr = Quaternion.identity;
    bool gotData, warned;

    void Update()
    {
        if (photonView.IsMine)
        {
            var rig = LocalRigReferences.Instance;
            if (rig == null || rig.head == null)
            {
                if (!warned) { warned = true; Debug.LogError("[NetworkedAvatar] No LocalRigReferences with a Head in this scene, so your avatar can't follow you. Select your XR Origin and run Bending > 3. Wire Selected XR Rig."); }
                return;
            }
            var l = rig.leftHand != null ? rig.leftHand : rig.head;
            var r = rig.rightHand != null ? rig.rightHand : rig.head;
            head.SetPositionAndRotation(rig.head.position, rig.head.rotation);
            leftHand.SetPositionAndRotation(l.position, l.rotation);
            rightHand.SetPositionAndRotation(r.position, r.rotation);
        }
        else if (gotData)
        {
            float t = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            Smooth(head, hp, hr, t);
            Smooth(leftHand, lp, lr, t);
            Smooth(rightHand, rp, rr, t);
        }
    }

    static void Smooth(Transform tr, Vector3 p, Quaternion r, float t)
    {
        tr.SetPositionAndRotation(Vector3.Lerp(tr.position, p, t), Quaternion.Slerp(tr.rotation, r, t));
    }

    // Add this component to the PhotonView's Observed Components. Synchronization: Unreliable.
    public void OnPhotonSerializeView(PhotonStream s, PhotonMessageInfo info)
    {
        if (s.IsWriting)
        {
            s.SendNext(head.position); s.SendNext(head.rotation);
            s.SendNext(leftHand.position); s.SendNext(leftHand.rotation);
            s.SendNext(rightHand.position); s.SendNext(rightHand.rotation);
        }
        else
        {
            hp = (Vector3)s.ReceiveNext(); hr = (Quaternion)s.ReceiveNext();
            lp = (Vector3)s.ReceiveNext(); lr = (Quaternion)s.ReceiveNext();
            rp = (Vector3)s.ReceiveNext(); rr = (Quaternion)s.ReceiveNext();
            if (!gotData)
            {
                gotData = true;
                head.SetPositionAndRotation(hp, hr);
                leftHand.SetPositionAndRotation(lp, lr);
                rightHand.SetPositionAndRotation(rp, rr);
            }
        }
    }
}