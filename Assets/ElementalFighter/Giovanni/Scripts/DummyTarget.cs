using UnityEngine;

public class DummyTarget : MonoBehaviour, IDamageable
{
    public float currentHealth = 100f;

    public void TakeDamage(float amount, ElementType element, GameObject attacker)
    {
        currentHealth -= amount;

        string attackerName = attacker != null ? attacker.name : "Unknown";
        Debug.Log($"[DummyTarget] Took {amount} {element} damage from {attackerName}. Remaining HP: {currentHealth}");

        if (currentHealth <= 0f)
        {
            Debug.Log("[DummyTarget] Health depleted. Resetting to 100 for testing.");
            currentHealth = 100f;
        }
    }
}