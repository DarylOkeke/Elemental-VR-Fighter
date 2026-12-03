using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ElementalProjectile : MonoBehaviour
{
    private GameObject owner;
    private ElementType element;
    private BendingStatSnapshot stats;
    private Rigidbody rb;
    private Collider col;
    private bool hasHit = false;
    private bool isHeld = false;
    private Transform holdAnchor;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
    }

    private void Update()
    {
        if (isHeld && holdAnchor != null)
        {
            transform.position = holdAnchor.position;
        }
    }

    // Instant launch (used by gesture-cast attacks)
    public void Initialize(GameObject attacker, ElementType activeElement, BendingStatSnapshot statSnapshot, Vector3 direction)
    {
        owner = attacker;
        element = activeElement;
        stats = statSnapshot;
        isHeld = false;

        transform.localScale = Vector3.one * stats.ScaleMultiplier;
        transform.forward = direction.normalized;

        ElementVisuals visuals = GetComponent<ElementVisuals>();
        if (visuals != null)
        {
            visuals.SetLaunchedState(activeElement);
        }

        rb.isKinematic = false;
        rb.linearVelocity = direction.normalized * stats.ProjectileSpeed;

        Destroy(gameObject, stats.Lifetime);
    }

    // State 1: Spawn in the player's hand as a deformable idle sphere
    public void BeginHold(GameObject attacker, ElementType activeElement, BendingStatSnapshot statSnapshot, Transform handAnchor)
    {
        owner = attacker;
        element = activeElement;
        stats = statSnapshot;
        holdAnchor = handAnchor;
        isHeld = true;

        transform.localScale = Vector3.one * stats.ScaleMultiplier;
        if (holdAnchor != null)
        {
            transform.position = holdAnchor.position;
        }

        if (!rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
        }

        rb.isKinematic = true;
        if (col != null)
        {
            col.enabled = false;
        }

        ElementVisuals visuals = GetComponent<ElementVisuals>();
        if (visuals != null)
        {
            visuals.SetIdleHeldState(activeElement);
        }
    }

    // State 2: Release from hand, morph into projectile shape + VFX, and launch
    public void ReleaseAndThrow(Vector3 throwDirection)
    {
        if (!isHeld)
        {
            return;
        }

        isHeld = false;
        holdAnchor = null;

        Vector3 dir = throwDirection.sqrMagnitude > 0.001f ? throwDirection.normalized : transform.forward;
        transform.forward = dir;

        ElementVisuals visuals = GetComponent<ElementVisuals>();
        if (visuals != null)
        {
            visuals.SetLaunchedState(element);
        }

        if (col != null)
        {
            col.enabled = true;
        }

        rb.isKinematic = false;
        rb.linearVelocity = dir * stats.ProjectileSpeed;

        Destroy(gameObject, stats.Lifetime);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (isHeld || hasHit)
        {
            return;
        }

        if (collision.gameObject == owner)
        {
            return;
        }

        hasHit = true;

        IDamageable damageable = collision.gameObject.GetComponent<IDamageable>();
        if (damageable != null)
        {
            damageable.TakeDamage(stats.Damage, element, owner);

            HitEvent hitEvent = new HitEvent(owner, collision.gameObject, element, stats.Damage);
            CombatEvents.RaiseHit(hitEvent);
        }

        Destroy(gameObject);
    }
}