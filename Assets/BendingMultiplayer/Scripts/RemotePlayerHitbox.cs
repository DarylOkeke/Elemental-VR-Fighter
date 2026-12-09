using Photon.Pun;
using UnityEngine;

/// <summary>
/// On the networked avatar prefab. On every client EXCEPT the owner this gives the avatar a body capsule
/// that implements IDamageable, so the teammates' orbs / thunder / tornado / rock beams hit it exactly like
/// they hit a DummyTarget. Damage is batched and forwarded to the owner's PlayerHealth.
/// IMPORTANT: the avatar prefab must have NO other colliders - the spell scripts destroy themselves on
/// any solid collider they touch, including your own avatar's.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class RemotePlayerHitbox : MonoBehaviourPun, IDamageable
{
    [Tooltip("Defaults to NetworkedAvatar.head. The capsule runs from the avatar root (floor) up to the head.")]
    public Transform head;
    public float radius = 0.28f;
    public float topPadding = 0.12f;
    public float flushInterval = 0.05f;

    private PlayerHealth health;
    private CapsuleCollider capsule;
    private Transform capsuleTransform;
    private float accumulated;
    private ElementType lastElement;
    private float lastFlush;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        if (head == null)
        {
            NetworkedAvatar avatar = GetComponent<NetworkedAvatar>();
            if (avatar != null)
            {
                head = avatar.head;
            }
        }

        GameObject go = new GameObject("RemoteHitCapsule");
        go.transform.SetParent(transform, false);
        capsuleTransform = go.transform;

        capsule = go.AddComponent<CapsuleCollider>();
        capsule.radius = radius;
        capsule.direction = 1;
        capsule.isTrigger = false;   // orbs ignore trigger colliders
        capsule.enabled = false;

        Rigidbody rb = go.AddComponent<Rigidbody>();   // kinematic body so the moving collider is cheap
        rb.isKinematic = true;
        rb.useGravity = false;
    }

    private void Start()
    {
        capsule.enabled = !photonView.IsMine;
    }

    private void LateUpdate()
    {
        if (photonView.IsMine || head == null)
        {
            return;
        }

        float floorY = transform.position.y;
        float height = Mathf.Max(radius * 2f, head.position.y + topPadding - floorY);
        capsule.height = height;
        capsuleTransform.SetPositionAndRotation(
            new Vector3(head.position.x, floorY + height * 0.5f, head.position.z),
            Quaternion.identity);
    }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        if (photonView.IsMine || damage <= 0f)
        {
            return;
        }
        accumulated += damage;
        lastElement = element;
    }

    private void Update()
    {
        if (photonView.IsMine || accumulated <= 0f || Time.time - lastFlush < flushInterval)
        {
            return;
        }

        lastFlush = Time.time;
        float amount = accumulated;
        accumulated = 0f;

        // Ultimates call TakeDamage every frame; batching keeps this at ~20 small RPCs/s.
        if (MatchManager.Instance != null && MatchManager.Instance.Phase == MatchPhase.Fighting)
        {
            health.SendDamageToOwner(amount, lastElement);
        }
    }
}