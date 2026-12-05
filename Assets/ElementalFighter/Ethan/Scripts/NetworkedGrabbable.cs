using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;   // XRI 3.x: also add  using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// Networked grabbable with ownership transfer.
/// Prefab setup: PhotonView (Ownership = Takeover; observed: PhotonTransformView + this), PhotonTransformView
/// (position + rotation), Rigidbody, XRGrabInteractable, this script.
///
/// Flow: grab -> RequestOwnership -> we become the owner and stream the transform; everyone else receives it.
/// If a 2nd player grabs it, they take over and the previous holder's grab is cancelled.
[RequireComponent(typeof(PhotonView), typeof(Rigidbody), typeof(UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable))]
public class NetworkedGrabbable : MonoBehaviourPun, IPunObservable, IPunOwnershipCallbacks
{
    [SerializeField] PhotonTransformView transformSync;

    UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable grab;
    Rigidbody rb;
    RigidbodyConstraints originalConstraints;
    bool heldLocally, heldRemotely;
    Vector3? pendingImpulse;
    Vector3 homePos;
    Quaternion homeRot;

    void Awake()
    {
        grab = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        rb = GetComponent<Rigidbody>();
        originalConstraints = rb.constraints;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;   // fast throws no longer tunnel through the floor
        homePos = transform.position;
        homeRot = transform.rotation;
        if (!transformSync) transformSync = GetComponent<PhotonTransformView>();
        photonView.OwnershipTransfer = OwnershipOption.Takeover;
    }

    void OnEnable()
    {
        grab.selectEntered.AddListener(OnSelectEntered);
        grab.selectExited.AddListener(OnSelectExited);
        grab.hoverEntered.AddListener(OnHoverEntered);
        PhotonNetwork.AddCallbackTarget(this);
        ApplyOwnershipState();
    }

    void OnDisable()
    {
        grab.selectEntered.RemoveListener(OnSelectEntered);
        grab.selectExited.RemoveListener(OnSelectExited);
        grab.hoverEntered.RemoveListener(OnHoverEntered);
        PhotonNetwork.RemoveCallbackTarget(this);
    }

    void Update()
    {
        // safety net: anything that still falls out of the world goes back to where it spawned
        if (photonView.IsMine && transform.position.y < -2f) ResetToHome();
    }

    void ResetToHome()
    {
        if (!rb.isKinematic)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
            rb.angularVelocity = Vector3.zero;
        }
        transform.SetPositionAndRotation(homePos, homeRot);
    }

    // Hovering with a direct hand pre-fetches ownership so a thrown object keeps its physics.
    void OnHoverEntered(HoverEnterEventArgs args)
    {
        if (args.interactorObject is UnityEngine.XR.Interaction.Toolkit.Interactors.XRRayInteractor) return;
        if (!photonView.IsMine && !heldRemotely) photonView.RequestOwnership();
    }

    void OnSelectEntered(SelectEnterEventArgs args)
    {
        heldLocally = true;
        if (!photonView.IsMine) photonView.RequestOwnership();
        ApplyOwnershipState();
    }

    void OnSelectExited(SelectExitEventArgs args)
    {
        heldLocally = false;
        ApplyOwnershipState();
    }

    /// Non-owners are frozen and just follow the owner's stream. While we hold something we don't own yet
    /// (request in flight) we stop applying the old owner's stream so the object doesn't fight our hand.
    void ApplyOwnershipState()
    {
        bool mine = photonView.IsMine;
        rb.constraints = (mine || heldLocally) ? originalConstraints : RigidbodyConstraints.FreezeAll;
        if (transformSync) transformSync.enabled = mine || !heldLocally;
    }

    /// Used by gust/push abilities: take ownership, then apply the impulse once we own it.
    public void PushWithOwnership(Vector3 impulse)
    {
        if (photonView.IsMine) { rb.AddForce(impulse, ForceMode.Impulse); return; }
        pendingImpulse = impulse;
        photonView.RequestOwnership();
    }

    // ---- IPunOwnershipCallbacks ----
    public void OnOwnershipRequest(PhotonView targetView, Player requestingPlayer) { }   // Takeover: nothing to approve
    public void OnOwnershipTransferFailed(PhotonView targetView, Player senderOfFailedRequest) { }

    public void OnOwnershipTransfered(PhotonView targetView, Player previousOwner)
    {
        if (targetView != photonView) return;

        if (!photonView.IsMine && heldLocally)      // someone else took it while we were holding it
        {
            if (grab.isSelected && grab.interactionManager != null)
                grab.interactionManager.CancelInteractableSelection((UnityEngine.XR.Interaction.Toolkit.Interactables.IXRSelectInteractable)grab);
            heldLocally = false;
        }
        ApplyOwnershipState();

        if (photonView.IsMine && pendingImpulse.HasValue)
        {
            rb.AddForce(pendingImpulse.Value, ForceMode.Impulse);
            pendingImpulse = null;
        }
    }

    // ---- IPunObservable: tiny extra payload so others know it's currently held ----
    public void OnPhotonSerializeView(PhotonStream stream, PhotonMessageInfo info)
    {
        if (stream.IsWriting) stream.SendNext(heldLocally);
        else heldRemotely = (bool)stream.ReceiveNext();
    }
}
