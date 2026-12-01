using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class ElementalProjectile : MonoBehaviour
{
    private GameObject owner;
    private ElementType element;
    private BendingStatSnapshot stats;
    private Rigidbody rb;
    private bool hasHit = false;

    public void Initialize(GameObject attacker, ElementType activeElement, BendingStatSnapshot statSnapshot, Vector3 direction)
    {
        owner = attacker;
        element = activeElement;
        stats = statSnapshot;

        transform.localScale = Vector3.one * stats.ScaleMultiplier;

        ElementVisuals visuals = GetComponent<ElementVisuals>();
        if (visuals != null)
        {
            visuals.ApplyElement(activeElement);
        }

        rb = GetComponent<Rigidbody>();
        rb.linearVelocity = direction.normalized * stats.ProjectileSpeed;

        Destroy(gameObject, stats.Lifetime);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (hasHit)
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