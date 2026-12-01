using UnityEngine;

public class ElementalShield : MonoBehaviour, IDamageable
{
    private ElementType element;
    private float currentDurability;

    public void Initialize(ElementType activeElement, BendingStatSnapshot statSnapshot)
    {
        element = activeElement;
        currentDurability = statSnapshot.ShieldDurability;

        transform.localScale = Vector3.one * statSnapshot.ScaleMultiplier;

        ElementVisuals visuals = GetComponent<ElementVisuals>();
        if (visuals != null)
        {
            visuals.ApplyElement(activeElement);
        }

        Destroy(gameObject, statSnapshot.Lifetime);
    }

    public void TakeDamage(float amount, ElementType incomingElement, GameObject attacker)
    {
        currentDurability -= amount;
        Debug.Log($"[ElementalShield] Blocked {amount} {incomingElement} damage. Durability left: {currentDurability}");

        if (currentDurability <= 0f)
        {
            Destroy(gameObject);
        }
    }
}