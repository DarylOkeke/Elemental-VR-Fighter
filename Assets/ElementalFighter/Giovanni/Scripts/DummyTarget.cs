using System.Collections;
using UnityEngine;

public class DummyTarget : MonoBehaviour, IDamageable
{
    public float maxHealth = 100f;
    public Color hitFlashColor = Color.red;

    private float currentHealth;
    private Renderer rend;
    private Color originalColor;

    private void Start()
    {
        currentHealth = maxHealth;
        rend = GetComponentInChildren<Renderer>();
        if (rend != null && rend.material.HasProperty("_BaseColor"))
        {
            originalColor = rend.material.GetColor("_BaseColor");
        }
    }

    public void TakeDamage(float damage, ElementType element, GameObject attacker)
    {
        currentHealth -= damage;
        Debug.Log($"{gameObject.name} took {damage} {element} damage! HP left: {currentHealth}");

        if (rend != null) StartCoroutine(FlashHit());

        if (currentHealth <= 0f)
        {
            // Reset HP so you can keep testing
            currentHealth = maxHealth;
            Debug.Log($"{gameObject.name} defeated — resetting HP.");
        }
    }

    private IEnumerator FlashHit()
    {
        if (rend.material.HasProperty("_BaseColor"))
        {
            rend.material.SetColor("_BaseColor", hitFlashColor);
            yield return new WaitForSeconds(0.15f);
            rend.material.SetColor("_BaseColor", originalColor);
        }
    }
}