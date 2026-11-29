using UnityEngine;

public interface IDamageable
{
    void TakeDamage(float amount, ElementType element, GameObject attacker);
}