using Photon.Pun;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// World-space button pressed by poking it with a hand (same "PlayerHand" tag convention as GestureZoneCollider).
/// The hand collider needs the tag; this object gets a trigger collider + kinematic rigidbody automatically.
/// Call Press() from an XR interactable / UI event if you'd rather not use hand colliders.
/// </summary>
[RequireComponent(typeof(Collider))]
public class PokeButton : MonoBehaviour
{
    public string handTag = "PlayerHand";
    [Tooltip("-1 = anyone. 0/1 = only the player sitting in that seat can press it.")]
    public int onlyForSeat = -1;
    public float cooldown = 0.6f;

    private float lastPress = -10f;
    public UnityEvent onPressed = new UnityEvent();

    private void Awake()
    {
        GetComponent<Collider>().isTrigger = true;
        if (!TryGetComponent<Rigidbody>(out _))
        {
            Rigidbody rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag(handTag))
        {
            Press();
        }
    }

    public void Press()
    {
        if (Time.time - lastPress < cooldown)
        {
            return;
        }
        if (onlyForSeat >= 0 && MatchKeys.SeatOf(PhotonNetwork.LocalPlayer) != onlyForSeat)
        {
            return;
        }

        lastPress = Time.time;
        onPressed?.Invoke();
    }
}